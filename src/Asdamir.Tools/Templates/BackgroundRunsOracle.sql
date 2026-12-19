-- Background runs — the store behind Asdamir.Data's background-run primitive, for ORACLE.
--
-- BackgroundRuns and its guarded state-transition procedures live in THIS app's own database. Called by
-- Asdamir.Data's DapperBackgroundRunStore through Asdamir.Data.Oracle, so each procedure keeps the SQL Server
-- one's name and parameters (p_<name>), returns a result set as an OUT SYS_REFCURSOR, and where the SQL Server
-- procedure ends with SELECT @@ROWCOUNT it opens a cursor over the number of rows it changed.
-- Running it again changes nothing (CREATE TABLE / INDEX IF NOT EXISTS, CREATE OR REPLACE).
SET DEFINE OFF

CREATE TABLE IF NOT EXISTS BackgroundRuns (
  RunId             RAW(16)        NOT NULL CONSTRAINT PK_BackgroundRuns PRIMARY KEY,
  TenantId          NVARCHAR2(128) NOT NULL,
  JobType           NVARCHAR2(200) NOT NULL,
  Payload           NCLOB,
  DedupKey          NVARCHAR2(256),
  State             NUMBER(3)      NOT NULL,   -- 0 Pending, 1 Running, 2 Completed, 3 Failed, 4 Interrupted
  ProgressCompleted NUMBER(10),
  ProgressTotal     NUMBER(10),
  ResultRef         NVARCHAR2(512),
  ErrorSummary      NVARCHAR2(2000),
  OwnerToken        NVARCHAR2(200),            -- node/process that owns a Running row (single-node today)
  CreatedAtUtc      TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  StartedAtUtc      TIMESTAMP(3),
  CompletedAtUtc    TIMESTAMP(3)
);

-- Dedup lookup: an active run of a (tenant, job type, dedup key). Text keys are indexed the way the session
-- compares text (without regard to case).
CREATE INDEX IF NOT EXISTS IX_BackgroundRuns_Dedup
  ON BackgroundRuns (NLSSORT(TenantId, 'NLS_SORT=BINARY_CI'), NLSSORT(JobType, 'NLS_SORT=BINARY_CI'), State);

CREATE OR REPLACE PROCEDURE BackgroundRuns_CreatePending (
  p_RunId    IN RAW,
  p_TenantId IN NVARCHAR2,
  p_JobType  IN NVARCHAR2,
  p_Payload  IN NCLOB,
  p_DedupKey IN NVARCHAR2) AS
BEGIN
  INSERT INTO BackgroundRuns (RunId, TenantId, JobType, Payload, DedupKey, State)
  VALUES (p_RunId, p_TenantId, p_JobType, p_Payload, p_DedupKey, 0);
END;
/

-- The id of the oldest active run for (tenant, job type, dedup key), else no row.
CREATE OR REPLACE PROCEDURE BackgroundRuns_FindActiveByDedup (
  p_TenantId IN NVARCHAR2,
  p_JobType  IN NVARCHAR2,
  p_DedupKey IN NVARCHAR2,
  p_result   OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT RunId
      FROM BackgroundRuns
     WHERE TenantId = p_TenantId
       AND JobType = p_JobType
       AND State IN (0, 1)
       AND ((p_DedupKey IS NULL AND DedupKey IS NULL) OR DedupKey = p_DedupKey)
     ORDER BY CreatedAtUtc ASC
     FETCH FIRST 1 ROWS ONLY;
END;
/

-- Tenant-scoped status read.
CREATE OR REPLACE PROCEDURE BackgroundRuns_Get (
  p_TenantId IN NVARCHAR2,
  p_RunId    IN RAW,
  p_result   OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT RunId, JobType, State, ProgressCompleted, ProgressTotal, ResultRef, ErrorSummary,
           CreatedAtUtc, StartedAtUtc, CompletedAtUtc
      FROM BackgroundRuns
     WHERE TenantId = p_TenantId AND RunId = p_RunId;
END;
/

-- Tenant-scoped payload read (kept apart from Get: the payload can be large).
CREATE OR REPLACE PROCEDURE BackgroundRuns_GetPayload (
  p_TenantId IN NVARCHAR2,
  p_RunId    IN RAW,
  p_result   OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR SELECT Payload FROM BackgroundRuns WHERE TenantId = p_TenantId AND RunId = p_RunId;
END;
/

-- Guarded Pending -> Running: a run in any other state changes no row.
CREATE OR REPLACE PROCEDURE BackgroundRuns_MarkRunning (
  p_TenantId   IN NVARCHAR2,
  p_RunId      IN RAW,
  p_OwnerToken IN NVARCHAR2,
  p_result     OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BackgroundRuns
     SET State = 1, OwnerToken = p_OwnerToken, StartedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE TenantId = p_TenantId AND RunId = p_RunId AND State = 0;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

-- Guarded Running -> Completed.
CREATE OR REPLACE PROCEDURE BackgroundRuns_MarkCompleted (
  p_TenantId  IN NVARCHAR2,
  p_RunId     IN RAW,
  p_ResultRef IN NVARCHAR2,
  p_result    OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BackgroundRuns
     SET State = 2, ResultRef = p_ResultRef, CompletedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE TenantId = p_TenantId AND RunId = p_RunId AND State = 1;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

-- Guarded Running -> Failed.
CREATE OR REPLACE PROCEDURE BackgroundRuns_MarkFailed (
  p_TenantId     IN NVARCHAR2,
  p_RunId        IN RAW,
  p_ErrorSummary IN NVARCHAR2,
  p_result       OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BackgroundRuns
     SET State = 3, ErrorSummary = p_ErrorSummary, CompletedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE TenantId = p_TenantId AND RunId = p_RunId AND State = 1;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

-- Progress (not a state transition; only an active run).
CREATE OR REPLACE PROCEDURE BackgroundRuns_UpdateProgress (
  p_TenantId  IN NVARCHAR2,
  p_RunId     IN RAW,
  p_Completed IN NUMBER,
  p_Total     IN NUMBER) AS
BEGIN
  UPDATE BackgroundRuns
     SET ProgressCompleted = p_Completed, ProgressTotal = p_Total
   WHERE TenantId = p_TenantId AND RunId = p_RunId AND State IN (0, 1);
END;
/

-- Restart recovery: every Pending / Running run left by a process that ended -> Interrupted (all tenants).
CREATE OR REPLACE PROCEDURE BackgroundRuns_RecoverInterrupted (p_result OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BackgroundRuns
     SET State = 4,
         ErrorSummary = COALESCE(ErrorSummary, N'Interrupted: owning process ended before completion.'),
         CompletedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE State IN (0, 1);
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/
