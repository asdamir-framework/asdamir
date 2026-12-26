-- The second step a user has is proved before another one is set up, and a session that was ended stays ended
-- (Asdamir Tools). Free mode: everything is in this app's OWN database.
--
--   dbo.TwoFactorCodes.ProvedAtUtc   a delivered code was answered under this sign-in, for a set-up only: when the
--                                    app accepts only an authenticator app and the user has the delivered code,
--                                    that code comes first. The password alone sets nothing up.
--   dbo.Users.SessionsEndedAtUtc     when the user's sessions were last ended. A session older than that is not
--                                    renewed, and an old spent refresh token of it is not "reuse": one kept copy
--                                    cannot end the user's new sessions again and again.
--   dbo.TwoFactorChallenge_Answer    ONE decision under the user's row: is the account locked, is the answer
--                                    right, the use of a code, the end of the sign-in, the failed attempt, the lock.
--   dbo.User_EndSessions             refresh tokens, the moment above, and every sign-in waiting for its second
--                                    step. Everything that ends a user's sessions goes through it.
--
-- An app generated before this file existed adds it to its db/migrations, after ..._freemode_second_step.sql and
-- ..._freemode_app_administration.sql, and runs `asdamir db apply` BEFORE the new Gateway starts.
-- Idempotent. The older procedures it does not name stay for the Gateway that is still running.
IF COL_LENGTH(N'dbo.TwoFactorCodes', N'ProvedAtUtc') IS NULL
    ALTER TABLE dbo.TwoFactorCodes ADD ProvedAtUtc DATETIME2(7) NULL;
GO
IF COL_LENGTH(N'dbo.Users', N'SessionsEndedAtUtc') IS NULL
    ALTER TABLE dbo.Users ADD SessionsEndedAtUtc DATETIME2(7) NULL;
GO

-- Starts (or restarts) an enrolment, unconfirmed. A CONFIRMED one is never replaced this way. The user's row is
-- locked first: two starts, or a start and a confirmation, take turns.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_BeginTotp
    @userId    INT,
    @secretEnc NVARCHAR(400)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @affected INT = 0, @row INT;
    BEGIN TRAN;
    SELECT @row = Id FROM dbo.Users WITH (UPDLOCK) WHERE Id = @userId;
    IF NOT EXISTS (SELECT 1 FROM dbo.UserSecondSteps WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 1)
    BEGIN
        DELETE FROM dbo.UserSecondSteps WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 0;
        INSERT INTO dbo.UserSecondSteps (UserId, Method, SecretEnc, IsConfirmed) VALUES (@userId, N'totp', @secretEnc, 0);
        SET @affected = 1;
    END
    COMMIT;
    SELECT @affected AS Affected;
END
GO

-- One valid code confirms the enrolment and spends its time step. In the same transaction, when they are given:
--   @secretEnc              the enrolment the code was checked against: a restarted one is not confirmed;
--   @hashes                 the recovery codes (a JSON array of digests) replace the old ones;
--   @token, @completion     the waiting sign-in receives the value that completes it. When it is no longer live -
--                           or @proofNeeded = 1 and nothing was proved under it - nothing at all is confirmed.
-- A set-up older than an hour is not confirmed: it is started again, with the checks of that moment.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_ConfirmTotp
    @userId      INT,
    @step        BIGINT,
    @secretEnc   NVARCHAR(400) = NULL,
    @hashes      NVARCHAR(MAX) = NULL,
    @token       NVARCHAR(64)  = NULL,
    @completion  NVARCHAR(64)  = NULL,
    @proofNeeded BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @now DATETIME2(7), @affected INT = 0, @live BIT = 1, @row INT;
    BEGIN TRAN;
    SELECT @row = Id FROM dbo.Users WITH (UPDLOCK) WHERE Id = @userId;
    SET @now = SYSUTCDATETIME();
    IF @token IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM dbo.TwoFactorCodes WITH (UPDLOCK)
         WHERE TwoFactorToken = @token AND UserId = @userId
           AND IsUsed = 0 AND ExpiresAtUtc > @now AND AttemptsRemaining > 0
           AND (@proofNeeded = 0 OR ProvedAtUtc IS NOT NULL))
        SET @live = 0;
    IF @live = 1
    BEGIN
        UPDATE dbo.UserSecondSteps
           SET IsConfirmed = 1, ConfirmedAtUtc = @now, LastAcceptedStep = @step, LastUsedAtUtc = @now
         WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 0
           AND CreatedAtUtc > DATEADD(HOUR, -1, @now)
           AND (@secretEnc IS NULL OR SecretEnc COLLATE Latin1_General_BIN2 = @secretEnc COLLATE Latin1_General_BIN2);
        SET @affected = @@ROWCOUNT;
    END
    IF @affected > 0 AND @hashes IS NOT NULL
    BEGIN
        DELETE FROM dbo.UserRecoveryCodes WHERE UserId = @userId;
        INSERT INTO dbo.UserRecoveryCodes (UserId, CodeHash)
        SELECT @userId, j.[value] FROM OPENJSON(@hashes) j WHERE LEN(j.[value]) = 64;
    END
    IF @affected > 0 AND @token IS NOT NULL
        UPDATE dbo.TwoFactorCodes SET Code = @completion WHERE TwoFactorToken = @token AND UserId = @userId;
    COMMIT;
    SELECT @affected AS Affected;
END
GO

-- Whose live sign-in is this, and was the second step the user already has proved under it?
CREATE OR ALTER PROCEDURE dbo.TwoFactorChallenge_Look
    @token NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP 1 UserId, CAST(CASE WHEN ProvedAtUtc IS NULL THEN 0 ELSE 1 END AS BIT) AS Proved
      FROM dbo.TwoFactorCodes
     WHERE TwoFactorToken = @token AND IsUsed = 0 AND ExpiresAtUtc > SYSUTCDATETIME() AND AttemptsRemaining > 0;
END
GO

-- One attempt at a waiting sign-in, decided under the user's row, so that every attempt of one user takes its
-- turn: a guess on another open sign-in sees the lock the guess before it caused.
-- The answer is ONE of: @code (the digest of a delivered code), @step (the time step of an authenticator code the
-- Gateway checked), @codeHash (the digest of a recovery code). None = a wrong answer. @prove = 1: a right answer
-- does not end the sign-in, it only allows a set-up under it. Outcome 1 = verified, 2 = wrong (counted here),
-- 3 = proved, 0 = nothing known or the account is locked.
CREATE OR ALTER PROCEDURE dbo.TwoFactorChallenge_Answer
    @token          NVARCHAR(64),
    @code           NVARCHAR(64) = NULL,
    @step           BIGINT       = NULL,
    @codeHash       NVARCHAR(64) = NULL,
    @prove          BIT          = 0,
    @max            INT          = 5,
    @lockoutMinutes INT          = 15
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @now DATETIME2(7), @userId INT, @locked DATETIME2(7), @outcome INT = 0, @right BIT = 0;

    SELECT TOP 1 @userId = UserId FROM dbo.TwoFactorCodes WHERE TwoFactorToken = @token;

    IF @userId IS NOT NULL
    BEGIN
        BEGIN TRAN;
        SELECT @locked = LockedUntilUtc FROM dbo.Users WITH (UPDLOCK) WHERE Id = @userId;
        SET @now = SYSUTCDATETIME();
        IF (@locked IS NULL OR @locked <= @now) AND EXISTS (
            SELECT 1 FROM dbo.TwoFactorCodes WITH (UPDLOCK)
             WHERE TwoFactorToken = @token AND IsUsed = 0 AND ExpiresAtUtc > @now AND AttemptsRemaining > 0)
        BEGIN
            IF @code IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM dbo.TwoFactorCodes
                            WHERE TwoFactorToken = @token AND LEN(Code) = 64
                              AND Code COLLATE Latin1_General_BIN2 = @code COLLATE Latin1_General_BIN2)
                    SET @right = 1;
            END
            ELSE IF @step IS NOT NULL
            BEGIN
                UPDATE dbo.UserSecondSteps
                   SET LastAcceptedStep = @step, LastUsedAtUtc = @now
                 WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 1
                   AND (LastAcceptedStep IS NULL OR LastAcceptedStep < @step);
                IF @@ROWCOUNT > 0 SET @right = 1;
            END
            ELSE IF @codeHash IS NOT NULL
            BEGIN
                UPDATE TOP (1) dbo.UserRecoveryCodes
                   SET UsedAtUtc = @now
                 WHERE UserId = @userId AND UsedAtUtc IS NULL
                   AND CodeHash COLLATE Latin1_General_BIN2 = @codeHash COLLATE Latin1_General_BIN2;
                IF @@ROWCOUNT > 0 SET @right = 1;
            END

            IF @right = 1 AND @prove = 1
            BEGIN
                UPDATE dbo.TwoFactorCodes SET ProvedAtUtc = @now, Code = N'-' WHERE TwoFactorToken = @token;
                SET @outcome = 3;
            END
            ELSE IF @right = 1
            BEGIN
                UPDATE dbo.TwoFactorCodes SET IsUsed = 1, UsedAtUtc = @now WHERE TwoFactorToken = @token;
                SET @outcome = 1;
            END
            ELSE
            BEGIN
                UPDATE dbo.TwoFactorCodes
                   SET AttemptsRemaining = AttemptsRemaining - 1, AttemptCount = AttemptCount + 1
                 WHERE TwoFactorToken = @token;
                -- A wrong answer counts like a wrong password (as User_IncrementFailedLogin).
                UPDATE dbo.Users
                   SET FailedLoginCount = FailedLoginCount + 1,
                       LockedUntilUtc = CASE WHEN FailedLoginCount + 1 >= @max THEN DATEADD(MINUTE, @lockoutMinutes, @now) ELSE LockedUntilUtc END
                 WHERE Id = @userId;
                SET @outcome = 2;
            END
        END
        COMMIT;
    END
    SELECT @outcome AS Outcome, CASE WHEN @outcome = 0 THEN NULL ELSE @userId END AS UserId;
END
GO

-- Every session of the user ends: no refresh token renews, no session that began before now does, and a sign-in
-- that waits for its second step (it began with the old password) is over.
CREATE OR ALTER PROCEDURE dbo.User_EndSessions
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now DATETIME2(7) = SYSUTCDATETIME();
    UPDATE dbo.Users SET SessionsEndedAtUtc = @now WHERE Id = @userId;
    UPDATE dbo.RefreshTokens SET RevokedAtUtc = @now WHERE UserId = @userId AND RevokedAtUtc IS NULL;
    UPDATE dbo.TwoFactorCodes SET IsUsed = 1, UsedAtUtc = @now WHERE UserId = @userId AND IsUsed = 0;
END
GO

CREATE OR ALTER PROCEDURE dbo.RefreshToken_RevokeAllByUser
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    EXEC dbo.User_EndSessions @userId = @userId;
END
GO

CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_EndSessions
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    EXEC dbo.User_EndSessions @userId = @userId;
    SELECT COUNT(*) FROM dbo.Users WHERE Id = @userId;
END
GO

CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_SetActive
    @userId   INT,
    @isActive BIT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users SET IsActive = @isActive, UpdatedAt = SYSUTCDATETIME() WHERE Id = @userId;
    DECLARE @rows INT = @@ROWCOUNT;
    IF @isActive = 0 EXEC dbo.User_EndSessions @userId = @userId;
    SELECT @rows;
END
GO

CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_SetPassword
    @userId  INT,
    @newHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @rows INT;
    BEGIN TRAN;
    UPDATE dbo.Users
       SET PasswordHash = @newHash, FailedLoginCount = 0, LockedUntilUtc = NULL, UpdatedAt = SYSUTCDATETIME()
     WHERE Id = @userId;
    SET @rows = @@ROWCOUNT;
    EXEC dbo.User_EndSessions @userId = @userId;
    COMMIT;
    SELECT @rows;
END
GO

CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_ResetSecondStep
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRAN;
    DELETE FROM dbo.UserSecondSteps WHERE UserId = @userId;
    DELETE FROM dbo.UserRecoveryCodes WHERE UserId = @userId;
    UPDATE dbo.Users SET IsTwoFactorEnabled = 0 WHERE Id = @userId AND IsTwoFactorEnabled = 1;
    EXEC dbo.User_EndSessions @userId = @userId;
    COMMIT;
    SELECT COUNT(*) FROM dbo.Users WHERE Id = @userId;
END
GO

-- One statement decides who spends a refresh token. Outcome: 1 = spent by this call, 2 = presented again after it
-- was spent (every session of that user is ended here), 0 = unknown, 3 = expired, 5 = the session is older than
-- @maxSessionSeconds, 6 = the session was ended already (an old copy of it is not reuse, and changes nothing).
CREATE OR ALTER PROCEDURE dbo.RefreshToken_ValidateAndRotate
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
            OR DATEDIFF_BIG(SECOND, ISNULL(SessionStartedAtUtc, CreatedAtUtc), @now) < @limit)
       AND NOT EXISTS (SELECT 1 FROM dbo.Users u
                        WHERE u.Id = dbo.RefreshTokens.UserId
                          AND u.SessionsEndedAtUtc > ISNULL(dbo.RefreshTokens.SessionStartedAtUtc, dbo.RefreshTokens.CreatedAtUtc));

    IF EXISTS (SELECT 1 FROM @claimed)
    BEGIN
        SELECT TOP 1 CAST(1 AS INT) AS Outcome, UserId, SessionStartedAtUtc FROM @claimed;
        RETURN;
    END

    DECLARE @outcome INT = 0, @userId INT, @revokedAt DATETIME2(7), @expiresAt DATETIME2(7), @startedAt DATETIME2(7), @ended BIT = 0;

    -- A revoked row wins over any other row with the same hash: presenting a spent token is reuse.
    SELECT TOP 1 @userId = UserId, @revokedAt = RevokedAtUtc, @expiresAt = ExpiresAtUtc,
                 @startedAt = ISNULL(SessionStartedAtUtc, CreatedAtUtc)
      FROM dbo.RefreshTokens
     WHERE TokenHash = @hash
     ORDER BY CASE WHEN RevokedAtUtc IS NOT NULL THEN 0 ELSE 1 END, Id DESC;

    IF @userId IS NOT NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM dbo.Users WHERE Id = @userId AND SessionsEndedAtUtc > @startedAt) SET @ended = 1;
        SET @outcome = CASE WHEN @ended = 1 THEN 6
                            WHEN @revokedAt IS NOT NULL THEN 2
                            WHEN @expiresAt <= @now THEN 3
                            ELSE 5 END;
        IF @outcome = 2 EXEC dbo.User_EndSessions @userId = @userId;
    END

    SELECT @outcome AS Outcome, @userId AS UserId,
           CASE WHEN @outcome IN (5, 6) THEN @startedAt END AS SessionStartedAtUtc;
END
GO

DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'SecondStep.ProofPrompt', N'tr-TR', N'Bu uygulama doğrulayıcı uygulama istiyor. Kurulumdan önce telefonunuza gönderilen kodu girin.'),
    (N'SecondStep.ProofPrompt', N'en-US', N'This app asks for an authenticator app. Before the set-up, enter the code sent to your phone.'),
    (N'SecondStep.ProofPrompt', N'ru-RU', N'Это приложение требует приложение-аутентификатор. Перед настройкой введите код, отправленный на ваш телефон.'),
    (N'Security.ProofPrompt', N'tr-TR', N'Hesabınızda SMS ile ikinci adım açık. Doğrulayıcı uygulama kurmak için önce telefonunuza bir kod gönderin ve onu girin.'),
    (N'Security.ProofPrompt', N'en-US', N'A second step by SMS is on for your account. To set up an authenticator app, first send a code to your phone and enter it.'),
    (N'Security.ProofPrompt', N'ru-RU', N'Для вашей учётной записи включён второй шаг по SMS. Чтобы настроить приложение-аутентификатор, сначала отправьте код на телефон и введите его.'),
    (N'Security.SendCode', N'tr-TR', N'Telefonuma kod gönder'),
    (N'Security.SendCode', N'en-US', N'Send a code to my phone'),
    (N'Security.SendCode', N'ru-RU', N'Отправить код на мой телефон'),
    (N'Security.ConfirmCode', N'tr-TR', N'Devam etmek için doğrulayıcı uygulamanızdaki kodu ya da bir kurtarma kodunu girin.'),
    (N'Security.ConfirmCode', N'en-US', N'To continue, enter a code from your authenticator app or one of your recovery codes.'),
    (N'Security.ConfirmCode', N'ru-RU', N'Чтобы продолжить, введите код из приложения-аутентификатора или один из резервных кодов.'),
    (N'error.auth.second_step_proof_required', N'tr-TR', N'Önce var olan ikinci adımınızı doğrulayın: telefonunuza bir kod gönderin ve onu girin.'),
    (N'error.auth.second_step_proof_required', N'en-US', N'First confirm the second step you already have: send a code to your phone and enter it.'),
    (N'error.auth.second_step_proof_required', N'ru-RU', N'Сначала подтвердите уже имеющийся второй шаг: отправьте код на телефон и введите его.'),
    (N'error.auth.second_step_unreachable', N'tr-TR', N'Telefonunuza kod gönderilemiyor. Bir yönetici ikinci adımınızı sıfırlayabilir.'),
    (N'error.auth.second_step_unreachable', N'en-US', N'A code cannot be sent to your phone. An administrator can reset your second step.'),
    (N'error.auth.second_step_unreachable', N'ru-RU', N'Не удаётся отправить код на ваш телефон. Администратор может сбросить ваш второй шаг.'),
    (N'error.auth.second_step_code_needed', N'tr-TR', N'Bunun için doğrulayıcı uygulamanızdaki bir kod ya da bir kurtarma kodu gerekir; parola tek başına yetmez.'),
    (N'error.auth.second_step_code_needed', N'en-US', N'This needs a code from your authenticator app or a recovery code; the password alone is not enough.'),
    (N'error.auth.second_step_code_needed', N'ru-RU', N'Для этого нужен код из приложения-аутентификатора или резервный код; одного пароля недостаточно.');

DECLARE @Key NVARCHAR(200), @Culture NVARCHAR(20), @Value NVARCHAR(MAX);
DECLARE seed_cur CURSOR LOCAL FAST_FORWARD FOR SELECT [Key],[Culture],[Value] FROM @Seed;
OPEN seed_cur;
FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC dbo.LocalizationResource_UpsertValue
        @key = @Key, @category = N'AppShell', @culture = @Culture, @value = @Value, @updatedBy = N'onboarding';
    FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
END
CLOSE seed_cur; DEALLOCATE seed_cur;
GO
