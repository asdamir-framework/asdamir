-- Free-mode management stored procedures — the app's OWN login / RBAC / menu / localization / config
-- read+write logic, reading the single-tenant management tables created by the companion
-- FreeModeManagementSchema.sql.
--
-- FREE MODE ONLY. Adapted from the canonical AsdamirVault procs with the multi-app dimension removed:
-- every @appId parameter and every `AppId = @appId OR AppId IS NULL` filter is gone, because a free
-- app's database belongs to exactly one app ("the app IS the tenant"). Column-shape notes:
--   * IsSuperAdmin — the free Users table has no operator/end-user split, so the auth procs project a
--     constant CAST(0 AS BIT); the UserAuth shape stays identical to commercial for the local store.
--   * [Context]    — the free RefreshTokens table has no Context column (single audience), so the
--     create/read procs drop it.
--   * TenantId     — the free LocalizationResource is single-tenant, so the upsert drops it.
--
-- Auth safety: removing the AppId dimension does NOT weaken any gate — there is no other app to leak
-- across in a single-app DB. Every RBAC decision (UserRoles -> RolePermissions -> Permissions, the
-- admin.access bypass, the UserMenuPermissions override, and the IsActive login filter) is preserved.
--
-- Idempotent: CREATE OR ALTER is re-appliable, and the journaled `db apply` runner skips an
-- already-applied migration anyway.

------------------------------------------------------------------------------------------------------
-- Login / identity
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[User_GetAuthByEmail]
    @email NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    -- IsActive = 1 IS the free login gate ("user exists + active"); there is no per-app grant to check.
    SELECT TOP 1 Id, Email, Name, PasswordHash, IsActive, IsTwoFactorEnabled,
                 PhoneNumber, PhoneNumberVerified, CAST(0 AS BIT) AS IsSuperAdmin
      FROM dbo.Users
     WHERE Email = @email AND IsActive = 1;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_GetAuthById]
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP 1 Id, Email, Name, PasswordHash, IsActive, IsTwoFactorEnabled,
                 PhoneNumber, PhoneNumberVerified, CAST(0 AS BIT) AS IsSuperAdmin
      FROM dbo.Users
     WHERE Id = @userId AND IsActive = 1;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_GetLockState]
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT LockedUntilUtc FROM dbo.Users WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_IncrementFailedLogin]
    @userId         INT,
    @max            INT,
    @lockoutMinutes INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users
       SET FailedLoginCount = FailedLoginCount + 1,
           LockedUntilUtc =
               CASE
                   WHEN FailedLoginCount + 1 >= @max THEN DATEADD(MINUTE, @lockoutMinutes, SYSUTCDATETIME())
                   ELSE LockedUntilUtc
               END
     WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_ResetFailedLogins]
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users SET FailedLoginCount = 0, LockedUntilUtc = NULL WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_ClearLockout]
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users
       SET LockedUntilUtc   = NULL,
           FailedLoginCount = 0
     WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_UpdatePasswordHash]
    @userId  INT,
    @newHash NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users SET PasswordHash = @newHash WHERE Id = @userId;
END
GO

-- Self-service password change (the profile menu's change-password endpoint calls this after verifying
-- the current password). Also resets the legacy ForcePasswordChange bit — the forced first-login flow is
-- gone (self-service is always available), but the column keeps a sane value. PasswordHash is NVARCHAR(500).
-- A sign-in rewrites a hash in an older scheme (PBKDF2-SHA256 before Core 2.9.0) with the password in hand.
-- ONLY the hash: User_ChangePassword below also clears ForcePasswordChange, and a starter password
-- rehashed at its first sign-in must still have to be changed.
CREATE OR ALTER PROCEDURE [dbo].[User_RehashPassword]
    @userId  INT,
    @newHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users SET PasswordHash = @newHash, UpdatedAt = SYSUTCDATETIME() WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[User_ChangePassword]
    @userId  INT,
    @newHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users
       SET PasswordHash        = @newHash,
           ForcePasswordChange = 0,
           UpdatedAt           = SYSUTCDATETIME()
     WHERE Id = @userId;
END
GO

------------------------------------------------------------------------------------------------------
-- RBAC — the user's permissions (source of the JWT `perm` claims). In free mode these come from the
-- local role chain (UserRoles -> RolePermissions -> Permissions), NOT the commercial UserAppRoles matrix.
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[User_GetPermissions]
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT DISTINCT p.Name
      FROM dbo.Permissions p
      INNER JOIN dbo.RolePermissions rp ON p.Id = rp.PermissionId
      INNER JOIN dbo.UserRoles ur ON rp.RoleId = ur.RoleId
      INNER JOIN dbo.Roles r ON r.Id = ur.RoleId
     WHERE ur.UserId = @UserId AND r.IsActive = 1;
END
GO

------------------------------------------------------------------------------------------------------
-- Sessions (refresh tokens) — no [Context] column in free mode (single audience).
------------------------------------------------------------------------------------------------------
-- A database created by an earlier version of this file has no session start on its tokens yet.
IF COL_LENGTH('dbo.RefreshTokens', 'SessionStartedAtUtc') IS NULL
    ALTER TABLE dbo.RefreshTokens ADD [SessionStartedAtUtc] DATETIME2(7) NULL;
GO

CREATE OR ALTER PROCEDURE [dbo].[RefreshToken_Create]
    @userId              INT,
    @hash                NVARCHAR(256),
    @expiresAtUtc        DATETIME2(7),
    @sessionStartedAtUtc DATETIME2(7) = NULL   -- NULL = this token starts a session (a sign-in)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.RefreshTokens (UserId, TokenHash, ExpiresAtUtc, SessionStartedAtUtc)
    VALUES (@userId, @hash, @expiresAtUtc, ISNULL(@sessionStartedAtUtc, SYSUTCDATETIME()));
END
GO

-- One statement decides who spends a refresh token. Reading it ("is it revoked?", "is it active?") and
-- revoking it in separate calls lets two requests presenting the same token both pass the reads before
-- either writes — both are then issued a fresh pair, and reuse is never noticed in the very race it exists
-- to catch. Outcome: 1 = spent by this call, 2 = presented again after it was spent (every token of that
-- user is revoked here), 0 = unknown, 3 = expired, 5 = the session is older than @maxSessionSeconds.
--
-- A session has a maximum lifetime: it is counted from the sign-in (SessionStartedAtUtc, handed on by each
-- renewal), so a session that keeps renewing still ends. A token refused for that reason is NOT revoked —
-- a revoked token presented again counts as reuse and would end the user's other sessions.
CREATE OR ALTER PROCEDURE [dbo].[RefreshToken_ValidateAndRotate]
    @hash              NVARCHAR(256),
    @maxSessionSeconds BIGINT = NULL          -- NULL or 0 = no maximum
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @now DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @limit BIGINT = NULLIF(@maxSessionSeconds, 0);
    DECLARE @claimed TABLE (UserId INT NOT NULL, SessionStartedAtUtc DATETIME2(7) NOT NULL);

    UPDATE dbo.RefreshTokens
       SET RevokedAtUtc = @now
    OUTPUT inserted.UserId, ISNULL(inserted.SessionStartedAtUtc, inserted.CreatedAtUtc)
      INTO @claimed (UserId, SessionStartedAtUtc)
     WHERE TokenHash    = @hash
       AND RevokedAtUtc IS NULL
       AND ExpiresAtUtc > @now
       AND (@limit IS NULL
            OR DATEDIFF_BIG(SECOND, ISNULL(SessionStartedAtUtc, CreatedAtUtc), @now) < @limit);

    IF EXISTS (SELECT 1 FROM @claimed)
    BEGIN
        SELECT TOP 1 CAST(1 AS INT) AS Outcome, UserId, SessionStartedAtUtc FROM @claimed;
        RETURN;
    END

    DECLARE @found BIT = 0, @userId INT, @revokedAt DATETIME2(7), @expiresAt DATETIME2(7), @startedAt DATETIME2(7);

    -- A revoked row wins over any other row with the same hash: presenting a spent token is reuse.
    SELECT TOP 1 @found = 1, @userId = UserId, @revokedAt = RevokedAtUtc, @expiresAt = ExpiresAtUtc,
                 @startedAt = ISNULL(SessionStartedAtUtc, CreatedAtUtc)
      FROM dbo.RefreshTokens
     WHERE TokenHash = @hash
     ORDER BY CASE WHEN RevokedAtUtc IS NOT NULL THEN 0 ELSE 1 END, Id DESC;

    IF @found = 0
    BEGIN
        SELECT CAST(0 AS INT) AS Outcome, CAST(NULL AS INT) AS UserId, CAST(NULL AS DATETIME2(7)) AS SessionStartedAtUtc;
        RETURN;
    END

    IF @revokedAt IS NOT NULL
    BEGIN
        UPDATE dbo.RefreshTokens
           SET RevokedAtUtc = @now
         WHERE UserId = @userId AND RevokedAtUtc IS NULL;

        SELECT CAST(2 AS INT) AS Outcome, @userId AS UserId, CAST(NULL AS DATETIME2(7)) AS SessionStartedAtUtc;
        RETURN;
    END

    IF @expiresAt <= @now
    BEGIN
        SELECT CAST(3 AS INT) AS Outcome, @userId AS UserId, CAST(NULL AS DATETIME2(7)) AS SessionStartedAtUtc;
        RETURN;
    END

    SELECT CAST(5 AS INT) AS Outcome, @userId AS UserId, @startedAt AS SessionStartedAtUtc;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[RefreshToken_RevokeAllByUser]
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.RefreshTokens
       SET RevokedAtUtc = SYSUTCDATETIME()
     WHERE UserId = @userId AND RevokedAtUtc IS NULL;
END
GO

------------------------------------------------------------------------------------------------------
-- Two-factor challenge. dbo.TwoFactorCodes.Code holds a KEYED DIGEST of the one-time code (64 hex
-- characters, computed by the Gateway with a key that never reaches the database) — never the code. A
-- reader of the table (a backup, a support query) can neither read a live code nor find it by trying
-- the million six-digit candidates.
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[TwoFactorChallenge_Create]
    @token     NVARCHAR(64),
    @userId    INT,
    @code      NVARCHAR(64),
    @attempts  INT,
    @expiresAt DATETIME2(7)
AS
BEGIN
    SET NOCOUNT ON;

    -- A shorter value is a caller that still sends the code itself; refuse it rather than store it.
    IF @code IS NULL OR LEN(@code) <> 64
    BEGIN
        ;THROW 51570, 'TwoFactorChallenge_Create: @code must be the 64-character digest, not the code.', 1;
    END

    INSERT INTO dbo.TwoFactorCodes (TwoFactorToken, UserId, Code, AttemptsRemaining, ExpiresAtUtc, IsUsed)
    VALUES (@token, @userId, @code, @attempts, @expiresAt, 0);
END
GO

-- One statement decides the attempt: a matching digest spends the challenge, anything else spends one of
-- its attempts. Checking and counting in two calls would let requests sent together all pass the check
-- before any of them was counted — more guesses than the challenge allows.
CREATE OR ALTER PROCEDURE [dbo].[TwoFactorChallenge_Redeem]
    @token NVARCHAR(64),
    @code  NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @hit TABLE (UserId INT NULL);

    UPDATE dbo.TwoFactorCodes
       SET IsUsed            = CASE WHEN Code = @code THEN 1 ELSE 0 END,
           UsedAtUtc         = CASE WHEN Code = @code THEN SYSUTCDATETIME() ELSE NULL END,
           AttemptCount      = AttemptCount + 1,
           AttemptsRemaining = AttemptsRemaining - CASE WHEN Code = @code THEN 0 ELSE 1 END
    OUTPUT CASE WHEN inserted.IsUsed = 1 THEN inserted.UserId END INTO @hit (UserId)
     WHERE TwoFactorToken    = @token
       AND IsUsed            = 0
       AND ExpiresAtUtc      > SYSUTCDATETIME()
       AND AttemptsRemaining > 0;

    SELECT UserId FROM @hit WHERE UserId IS NOT NULL;
END
GO

------------------------------------------------------------------------------------------------------
-- Navigation menu — permission-filtered. No AppId dimension in free mode.
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[Menu_GetByUserPermissions]
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- A menu is offered only while it AND every menu above it are active. "under" is what is NOT offered:
    -- every passive menu and every active menu beneath one, at any depth. The walk descends only into
    -- active menus, so a loop of parents ends (it is entered only through a passive member).
    DECLARE @under TABLE (Id INT NOT NULL);
    ;WITH under AS (
        SELECT m.Id FROM dbo.Menus m WHERE m.IsActive = 0
        UNION ALL
        SELECT c.Id FROM dbo.Menus c JOIN under u ON c.ParentId = u.Id WHERE c.IsActive = 1
    )
    INSERT INTO @under (Id) SELECT Id FROM under;

    -- admin.access bypass: see every active menu.
    IF EXISTS (SELECT 1 FROM dbo.UserRoles ur
               JOIN dbo.Roles r ON r.Id = ur.RoleId AND r.IsActive = 1
               JOIN dbo.RolePermissions rp ON ur.RoleId = rp.RoleId
               JOIN dbo.Permissions p ON rp.PermissionId = p.Id
               WHERE ur.UserId = @UserId AND p.Name = 'admin.access')
    BEGIN
        SELECT Id, Name, Description, Icon, Url, ParentId, [Order], IsActive, IsVisible, PermissionId,
               CreatedAtUtc, UpdatedAtUtc, CreatedBy, UpdatedBy
          FROM dbo.Menus
         WHERE IsActive = 1
           AND Id NOT IN (SELECT Id FROM @under)
         ORDER BY [Order], Name;
        RETURN;
    END

    SELECT m.Id, m.Name, m.Description, m.Icon, m.Url, m.ParentId, m.[Order], m.IsActive, m.IsVisible,
           m.PermissionId, m.CreatedAtUtc, m.UpdatedAtUtc, m.CreatedBy, m.UpdatedBy
      FROM dbo.Menus m
      OUTER APPLY (
            SELECT TOP 1 ump.CanView
              FROM dbo.UserMenuPermissions ump
             WHERE ump.UserId = @UserId AND ump.MenuId = m.Id
               AND (ump.ExpiresAt IS NULL OR ump.ExpiresAt > SYSUTCDATETIME())
             ORDER BY ump.Id DESC
      ) ov
     WHERE m.IsActive = 1
       AND m.Id NOT IN (SELECT Id FROM @under)
       AND (
            CASE
                WHEN ov.CanView IS NOT NULL THEN ov.CanView                  -- override wins (grant/deny)
                WHEN m.PermissionId IS NULL THEN 1                            -- unguarded menu
                WHEN EXISTS (SELECT 1 FROM dbo.UserRoles ur
                              JOIN dbo.Roles r ON r.Id = ur.RoleId AND r.IsActive = 1
                              JOIN dbo.RolePermissions rp ON ur.RoleId = rp.RoleId
                             WHERE ur.UserId = @UserId AND rp.PermissionId = m.PermissionId) THEN 1
                ELSE 0
            END = 1
       )
     ORDER BY m.[Order], m.Name;
END
GO

------------------------------------------------------------------------------------------------------
-- Localization — read the culture map + upsert a value. Single-tenant (no AppId, no TenantId).
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[Localization_GetMapForApp]
    @culture NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Key], [Value]
      FROM dbo.LocalizationResource
     WHERE Culture = @culture;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[LocalizationResource_UpsertValue]
    @key       NVARCHAR(200),
    @category  NVARCHAR(100),
    @culture   NVARCHAR(20),
    @value     NVARCHAR(MAX),
    @updatedBy NVARCHAR(256) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    MERGE dbo.LocalizationResource AS t
    USING (SELECT @key AS [Key], @culture AS Culture) AS s
       ON t.[Key] = s.[Key] AND t.Culture = s.Culture
    WHEN MATCHED THEN
        UPDATE SET Category = @category, [Value] = @value,
                   UpdatedAtUtc = SYSUTCDATETIME(), UpdatedBy = @updatedBy
    WHEN NOT MATCHED THEN
        INSERT ([Key], Category, Culture, [Value], UpdatedBy)
        VALUES (@key, @category, @culture, @value, @updatedBy);
END
GO

------------------------------------------------------------------------------------------------------
-- Runtime configuration — all active rows. Single-tenant (no AppId). The free schema keeps only
-- UpdatedAtUtc, so it is projected AS UpdatedAt to preserve the commercial output shape.
-- IsActive = 1: an inactive row does not apply, as in the framework's configuration source that the
-- rest of the Gateway reads (until Tools 2.12.6 this returned every row, so the session answer used a
-- row the sign-in rules ignored).
------------------------------------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[AppConfiguration_GetAll]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, [Key], Value, IsActive, IsEncrypted, Category, Description,
           CreatedAt, UpdatedAtUtc AS UpdatedAt, CreatedBy, UpdatedBy
      FROM dbo.AppConfigurations
     WHERE IsActive = 1
     ORDER BY [Key];
END
GO
