-- Sessions that were ended stay ended after a restart (Asdamir Tools), for ORACLE. What the SQL Server form does:
-- the Gateway reads Users.SessionsEndedAtUtc when it starts and every half minute, and refuses an access token issued
-- before it. One moment per user; nothing is added to a table. Idempotent.
SET DEFINE OFF

-- Whose sessions were ended in the last p_withinMinutes. NowUtc is this server's clock: the Gateway issues its tokens
-- by its own, and the two need not agree.
CREATE OR REPLACE PROCEDURE EndedSession_List (
  p_withinMinutes IN NUMBER,
  p_result        OUT SYS_REFCURSOR) AS
  v_now TIMESTAMP(7) := SYS_EXTRACT_UTC(SYSTIMESTAMP);
BEGIN
  OPEN p_result FOR
    SELECT Id AS UserId, SessionsEndedAtUtc, v_now AS NowUtc
      FROM Users
     WHERE SessionsEndedAtUtc > v_now - NUMTODSINTERVAL(p_withinMinutes, 'MINUTE');
END;
/
