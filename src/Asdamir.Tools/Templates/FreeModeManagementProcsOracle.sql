-- Free-mode management stored procedures, for ORACLE — the app's OWN sign-in / roles / menu / localization /
-- settings logic over the tables of FreeModeManagementSchemaOracle.sql.
--
-- The Oracle form of FreeModeManagementProcs.sql. Each procedure is written to be called by the SAME generated
-- C# that calls the SQL Server one (Asdamir.Data.Oracle): dbo.X is X, a parameter @name is p_name, and each
-- result set of the SQL Server procedure is one OUT SYS_REFCURSOR with the same columns. A procedure never
-- commits: it runs in the caller's transaction.
--
-- Running it again changes nothing (CREATE OR REPLACE).
SET DEFINE OFF

-- Whole seconds from one time to another (what T-SQL's DATEDIFF_BIG(SECOND, …) is used for here).
CREATE OR REPLACE FUNCTION Asdamir_SecondsBetween (p_from IN TIMESTAMP_UNCONSTRAINED, p_to IN TIMESTAMP_UNCONSTRAINED)
  RETURN NUMBER DETERMINISTIC AS
  v_d INTERVAL DAY(9) TO SECOND(6) := p_to - p_from;
BEGIN
  RETURN TRUNC(EXTRACT(DAY FROM v_d) * 86400 + EXTRACT(HOUR FROM v_d) * 3600 + EXTRACT(MINUTE FROM v_d) * 60 + EXTRACT(SECOND FROM v_d));
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Sign-in / identity
-- ---------------------------------------------------------------------------------------------------
-- IsActive = 1 IS the free sign-in gate ("the user exists and is active"); there is no per-app grant to check.
-- The free Users table has no operator / end-user split, so IsSuperAdmin is always 0.
CREATE OR REPLACE PROCEDURE User_GetAuthByEmail (
  p_email  IN NVARCHAR2,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Email, Name, PasswordHash, IsActive, IsTwoFactorEnabled,
           PhoneNumber, PhoneNumberVerified, CAST(0 AS NUMBER(1)) AS IsSuperAdmin
      FROM Users
     WHERE Email = p_email AND IsActive = 1
     FETCH FIRST 1 ROWS ONLY;
END;
/

CREATE OR REPLACE PROCEDURE User_GetAuthById (
  p_userId IN NUMBER,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Email, Name, PasswordHash, IsActive, IsTwoFactorEnabled,
           PhoneNumber, PhoneNumberVerified, CAST(0 AS NUMBER(1)) AS IsSuperAdmin
      FROM Users
     WHERE Id = p_userId AND IsActive = 1;
END;
/

CREATE OR REPLACE PROCEDURE User_GetLockState (
  p_userId IN NUMBER,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR SELECT LockedUntilUtc FROM Users WHERE Id = p_userId;
END;
/

CREATE OR REPLACE PROCEDURE User_IncrementFailedLogin (
  p_userId         IN NUMBER,
  p_max            IN NUMBER,
  p_lockoutMinutes IN NUMBER) AS
BEGIN
  UPDATE Users
     SET FailedLoginCount = FailedLoginCount + 1,
         LockedUntilUtc = CASE
                            WHEN FailedLoginCount + 1 >= p_max
                              THEN SYS_EXTRACT_UTC(SYSTIMESTAMP) + NUMTODSINTERVAL(p_lockoutMinutes, 'MINUTE')
                            ELSE LockedUntilUtc
                          END
   WHERE Id = p_userId;
END;
/

CREATE OR REPLACE PROCEDURE User_ResetFailedLogins (p_userId IN NUMBER) AS
BEGIN
  UPDATE Users SET FailedLoginCount = 0, LockedUntilUtc = NULL WHERE Id = p_userId;
END;
/

CREATE OR REPLACE PROCEDURE User_ClearLockout (p_userId IN NUMBER) AS
BEGIN
  UPDATE Users SET LockedUntilUtc = NULL, FailedLoginCount = 0 WHERE Id = p_userId;
END;
/

CREATE OR REPLACE PROCEDURE User_UpdatePasswordHash (
  p_userId  IN NUMBER,
  p_newHash IN NVARCHAR2) AS
BEGIN
  UPDATE Users SET PasswordHash = p_newHash WHERE Id = p_userId;
END;
/

-- A sign-in rewrites a hash in an older scheme with the password in hand. ONLY the hash: User_ChangePassword
-- below also clears ForcePasswordChange, and a starter password rehashed at its first sign-in must still have
-- to be changed.
CREATE OR REPLACE PROCEDURE User_RehashPassword (
  p_userId  IN NUMBER,
  p_newHash IN NVARCHAR2) AS
BEGIN
  UPDATE Users SET PasswordHash = p_newHash, UpdatedAt = SYS_EXTRACT_UTC(SYSTIMESTAMP) WHERE Id = p_userId;
END;
/

-- Self-service password change (called after the current password was verified).
CREATE OR REPLACE PROCEDURE User_ChangePassword (
  p_userId  IN NUMBER,
  p_newHash IN NVARCHAR2) AS
BEGIN
  UPDATE Users
     SET PasswordHash        = p_newHash,
         ForcePasswordChange = 0,
         UpdatedAt           = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE Id = p_userId;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- The user's permissions (the token's `perm` claims): UserRoles -> RolePermissions -> Permissions.
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE User_GetPermissions (
  p_UserId IN NUMBER,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT p.Name
      FROM Permissions p
      JOIN RolePermissions rp ON p.Id = rp.PermissionId
      JOIN UserRoles ur ON rp.RoleId = ur.RoleId
     WHERE ur.UserId = p_UserId;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Sessions (refresh tokens)
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE RefreshToken_Create (
  p_userId              IN NUMBER,
  p_hash                IN NVARCHAR2,
  p_expiresAtUtc        IN TIMESTAMP_UNCONSTRAINED,
  p_sessionStartedAtUtc IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL) AS   -- NULL = this token starts a session (a sign-in)
BEGIN
  INSERT INTO RefreshTokens (UserId, TokenHash, ExpiresAtUtc, SessionStartedAtUtc)
  VALUES (p_userId, p_hash, p_expiresAtUtc, NVL(p_sessionStartedAtUtc, SYS_EXTRACT_UTC(SYSTIMESTAMP)));
END;
/

-- One statement decides who spends a refresh token. Reading it and revoking it in separate calls lets two
-- requests presenting the same token both pass the reads before either writes — both are then issued a fresh
-- pair, and reuse is never noticed in the very race it exists to catch. Outcome: 1 = spent by this call,
-- 2 = presented again after it was spent (every token of that user is revoked here), 0 = unknown,
-- 3 = expired, 5 = the session is older than p_maxSessionSeconds.
--
-- A session has a maximum lifetime, counted from the sign-in (SessionStartedAtUtc, handed on by each renewal).
-- A token refused for that reason is NOT revoked: a revoked token presented again counts as reuse and would
-- end the user's other sessions.
CREATE OR REPLACE PROCEDURE RefreshToken_ValidateAndRotate (
  p_hash              IN NVARCHAR2,
  p_maxSessionSeconds IN NUMBER DEFAULT NULL,           -- NULL or 0 = no maximum
  p_result            OUT SYS_REFCURSOR) AS
  TYPE t_ids IS TABLE OF NUMBER(10);
  TYPE t_times IS TABLE OF TIMESTAMP(7);
  v_users     t_ids;
  v_starts    t_times;
  v_now       TIMESTAMP(7) := SYS_EXTRACT_UTC(SYSTIMESTAMP);
  v_limit     NUMBER := NULLIF(p_maxSessionSeconds, 0);
  v_outcome   NUMBER(10) := 0;
  v_userId    NUMBER(10);
  v_revokedAt TIMESTAMP(7);
  v_expiresAt TIMESTAMP(7);
  v_startedAt TIMESTAMP(7);
  v_outStart  TIMESTAMP(7);
BEGIN
  -- The atomic spend. Every condition that makes a token redeemable is in this one predicate.
  UPDATE RefreshTokens
     SET RevokedAtUtc = v_now
   WHERE TokenHash = p_hash
     AND RevokedAtUtc IS NULL
     AND ExpiresAtUtc > v_now
     AND (v_limit IS NULL
          OR Asdamir_SecondsBetween(NVL(SessionStartedAtUtc, CreatedAtUtc), v_now) < v_limit)
  RETURNING UserId, NVL(SessionStartedAtUtc, CreatedAtUtc) BULK COLLECT INTO v_users, v_starts;

  IF v_users.COUNT > 0 THEN
    v_outcome := 1;
    v_userId := v_users(1);
    v_outStart := v_starts(1);
  ELSE
    -- Not spent by this call: say why (and act on reuse). A revoked row wins over any other row with the
    -- same hash — presenting a spent token is reuse.
    BEGIN
      SELECT UserId, RevokedAtUtc, ExpiresAtUtc, StartedAt
        INTO v_userId, v_revokedAt, v_expiresAt, v_startedAt
        FROM (SELECT UserId, RevokedAtUtc, ExpiresAtUtc, NVL(SessionStartedAtUtc, CreatedAtUtc) AS StartedAt
                FROM RefreshTokens
               WHERE TokenHash = p_hash
               ORDER BY CASE WHEN RevokedAtUtc IS NOT NULL THEN 0 ELSE 1 END, Id DESC)
       WHERE ROWNUM = 1;

      IF v_revokedAt IS NOT NULL THEN
        UPDATE RefreshTokens SET RevokedAtUtc = v_now WHERE UserId = v_userId AND RevokedAtUtc IS NULL;
        v_outcome := 2;
      ELSIF v_expiresAt <= v_now THEN
        v_outcome := 3;
      ELSE
        v_outcome := 5;
        v_outStart := v_startedAt;
      END IF;
    EXCEPTION
      WHEN NO_DATA_FOUND THEN
        v_outcome := 0;
        v_userId := NULL;
    END;
  END IF;

  OPEN p_result FOR
    SELECT CAST(v_outcome AS NUMBER(10)) AS Outcome, CAST(v_userId AS NUMBER(10)) AS UserId,
           CAST(v_outStart AS TIMESTAMP(7)) AS SessionStartedAtUtc
      FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE RefreshToken_RevokeAllByUser (p_userId IN NUMBER) AS
BEGIN
  UPDATE RefreshTokens
     SET RevokedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE UserId = p_userId AND RevokedAtUtc IS NULL;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Two-factor challenge. TwoFactorCodes.Code holds a KEYED DIGEST of the one-time code (64 hex characters,
-- computed by the Gateway with a key that never reaches the database) — never the code itself.
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE TwoFactorChallenge_Create (
  p_token     IN NVARCHAR2,
  p_userId    IN NUMBER,
  p_code      IN NVARCHAR2,
  p_attempts  IN NUMBER,
  p_expiresAt IN TIMESTAMP_UNCONSTRAINED) AS
BEGIN
  -- A shorter value is a caller that still sends the code itself; refuse it rather than store it.
  IF p_code IS NULL OR LENGTH(p_code) <> 64 THEN
    RAISE_APPLICATION_ERROR(-20570, 'TwoFactorChallenge_Create: p_code must be the 64-character digest, not the code.');
  END IF;

  INSERT INTO TwoFactorCodes (TwoFactorToken, UserId, Code, AttemptsRemaining, ExpiresAtUtc, IsUsed)
  VALUES (p_token, p_userId, p_code, p_attempts, p_expiresAt, 0);
END;
/

-- One statement decides the attempt: a matching digest spends the challenge, anything else spends one of its
-- attempts. Checking and counting in two calls would let requests sent together all pass the check before any
-- of them was counted. The digest is compared exactly: it is not text, and the session's case-insensitive
-- rule must not decide whether two match. Inside a CASE the two sort keys are compared as their hex text:
-- there (unlike in a WHERE) Oracle evaluates NLSSORT(a, BINARY) = NLSSORT(b, BINARY) by the session's rule
-- and calls two digests that differ only in case equal (measured 2026-12-20).
-- Answers the user's id on a match, no row otherwise.
CREATE OR REPLACE PROCEDURE TwoFactorChallenge_Redeem (
  p_token  IN NVARCHAR2,
  p_code   IN NVARCHAR2,
  p_result OUT SYS_REFCURSOR) AS
  TYPE t_ids IS TABLE OF NUMBER(10);
  v_hit    t_ids;
  v_now    TIMESTAMP(7) := SYS_EXTRACT_UTC(SYSTIMESTAMP);
  v_userId NUMBER(10);
BEGIN
  UPDATE TwoFactorCodes
     SET IsUsed            = CASE WHEN RAWTOHEX(NLSSORT(Code, 'NLS_SORT=BINARY')) = RAWTOHEX(NLSSORT(p_code, 'NLS_SORT=BINARY')) THEN 1 ELSE 0 END,
         UsedAtUtc         = CASE WHEN RAWTOHEX(NLSSORT(Code, 'NLS_SORT=BINARY')) = RAWTOHEX(NLSSORT(p_code, 'NLS_SORT=BINARY')) THEN v_now ELSE NULL END,
         AttemptCount      = AttemptCount + 1,
         AttemptsRemaining = AttemptsRemaining - CASE WHEN RAWTOHEX(NLSSORT(Code, 'NLS_SORT=BINARY')) = RAWTOHEX(NLSSORT(p_code, 'NLS_SORT=BINARY')) THEN 0 ELSE 1 END
   WHERE TwoFactorToken    = p_token
     AND IsUsed            = 0
     AND ExpiresAtUtc      > v_now
     AND AttemptsRemaining > 0
  RETURNING CASE WHEN RAWTOHEX(NLSSORT(Code, 'NLS_SORT=BINARY')) = RAWTOHEX(NLSSORT(p_code, 'NLS_SORT=BINARY')) THEN UserId END BULK COLLECT INTO v_hit;

  IF v_hit.COUNT > 0 THEN
    FOR i IN 1 .. v_hit.COUNT LOOP
      IF v_hit(i) IS NOT NULL THEN v_userId := v_hit(i); END IF;
    END LOOP;
  END IF;

  OPEN p_result FOR SELECT CAST(v_userId AS NUMBER(10)) AS UserId FROM dual WHERE v_userId IS NOT NULL;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Navigation menu, filtered by what the user may see.
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE Menu_GetByUserPermissions (
  p_UserId IN NUMBER,
  p_result OUT SYS_REFCURSOR) AS
  v_admin NUMBER;
BEGIN
  -- admin.access: every active menu.
  SELECT COUNT(*) INTO v_admin
    FROM UserRoles ur
    JOIN RolePermissions rp ON ur.RoleId = rp.RoleId
    JOIN Permissions p ON rp.PermissionId = p.Id
   WHERE ur.UserId = p_UserId AND p.Name = N'admin.access';

  IF v_admin > 0 THEN
    OPEN p_result FOR
      WITH under (Id) AS (
        -- not offered: every passive menu and every active menu beneath one, at any depth
        SELECT m.Id FROM Menus m WHERE m.IsActive = 0
        UNION ALL
        SELECT c.Id FROM Menus c JOIN under u ON c.ParentId = u.Id WHERE c.IsActive = 1
      )
      SELECT Id, Name, Description, Icon, Url, ParentId, "Order", IsActive, IsVisible, PermissionId,
             CreatedAtUtc, UpdatedAtUtc, CreatedBy, UpdatedBy
        FROM Menus
       WHERE IsActive = 1
         AND Id NOT IN (SELECT Id FROM under)
       ORDER BY "Order", Name;
  ELSE
    OPEN p_result FOR
      WITH under (Id) AS (
        -- not offered: every passive menu and every active menu beneath one, at any depth
        SELECT m.Id FROM Menus m WHERE m.IsActive = 0
        UNION ALL
        SELECT c.Id FROM Menus c JOIN under u ON c.ParentId = u.Id WHERE c.IsActive = 1
      )
      SELECT m.Id, m.Name, m.Description, m.Icon, m.Url, m.ParentId, m."Order", m.IsActive, m.IsVisible,
             m.PermissionId, m.CreatedAtUtc, m.UpdatedAtUtc, m.CreatedBy, m.UpdatedBy
        FROM Menus m
       CROSS APPLY (
             -- the newest override that has not expired; one row always (NULL = none)
             SELECT MAX(ump.CanView) KEEP (DENSE_RANK LAST ORDER BY ump.Id) AS CanView
               FROM UserMenuPermissions ump
              WHERE ump.UserId = p_UserId AND ump.MenuId = m.Id
                AND (ump.ExpiresAt IS NULL OR ump.ExpiresAt > SYS_EXTRACT_UTC(SYSTIMESTAMP))
       ) ov
       WHERE m.IsActive = 1
         AND m.Id NOT IN (SELECT Id FROM under)
         AND CASE
               WHEN ov.CanView IS NOT NULL THEN ov.CanView                   -- override wins (grant/deny)
               WHEN m.PermissionId IS NULL THEN 1                            -- unguarded menu
               WHEN EXISTS (SELECT 1 FROM UserRoles ur
                             JOIN RolePermissions rp ON ur.RoleId = rp.RoleId
                            WHERE ur.UserId = p_UserId AND rp.PermissionId = m.PermissionId) THEN 1
               ELSE 0
             END = 1
       ORDER BY m."Order", m.Name;
  END IF;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Localization: the texts of one culture, and the writer every seed goes through.
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE Localization_GetMapForApp (
  p_culture IN NVARCHAR2,
  p_result  OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR SELECT Key, Value FROM LocalizationResource WHERE Culture = p_culture;
END;
/

CREATE OR REPLACE PROCEDURE LocalizationResource_UpsertValue (
  p_key       IN NVARCHAR2,
  p_category  IN NVARCHAR2,
  p_culture   IN NVARCHAR2,
  p_value     IN NCLOB,
  p_updatedBy IN NVARCHAR2 DEFAULT NULL) AS
BEGIN
  MERGE INTO LocalizationResource t
  USING (SELECT p_key AS K, p_culture AS C FROM dual) s
     ON (t.Key = s.K AND t.Culture = s.C)
  WHEN MATCHED THEN
    UPDATE SET t.Category = p_category, t.Value = p_value,
               t.UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP), t.UpdatedBy = p_updatedBy
  WHEN NOT MATCHED THEN
    INSERT (Key, Category, Culture, Value, UpdatedBy)
    VALUES (p_key, p_category, p_culture, p_value, p_updatedBy);
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Settings: every row that applies. An inactive row does not, as in the framework's configuration source.
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE AppConfiguration_GetAll (p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Key, Value, IsActive, IsEncrypted, Category, Description,
           CreatedAt, UpdatedAtUtc AS UpdatedAt, CreatedBy, UpdatedBy
      FROM AppConfigurations
     WHERE IsActive = 1
     ORDER BY Key;
END;
/
