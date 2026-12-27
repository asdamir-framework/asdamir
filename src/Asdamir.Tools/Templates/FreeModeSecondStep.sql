-- The second step of a sign-in for this app (Asdamir Tools): an authenticator app (RFC 6238), recovery codes,
-- and a code by SMS or e-mail. Free mode: everything is in this app's OWN database.
--
--   dbo.UserSecondSteps      a user's authenticator enrolment: the key (encrypted by the Gateway with
--                            Security:EncryptionKey), whether it was confirmed, the last time step accepted
--                            (a code is accepted once).
--   dbo.UserRecoveryCodes    ten single-use codes, stored only as keyed digests.
--   TwoFactor:Required       who must use a second step: none (whoever set one up) | admins | all
--   TwoFactor:Methods        what counts, comma separated: totp, recovery, sms (the code this app's own
--                            ITwoFactorCodeSender delivers, by whatever route that is)
--   TwoFactor:AdminFloor     remind (seeded) | enforce. enforce: an administrator (the Admin role, or a
--                            role that may manage users or roles) cannot sign in
--                            without a second step, whatever TwoFactor:Required says.
--   TwoFactor:Issuer         the name an authenticator app shows beside the account.
--
-- Nothing changes for an existing user until someone chooses: seeded none + every method + remind.
-- An app generated before this file existed adds it to its db/migrations and runs `asdamir db apply`.
-- Idempotent: every object is guarded; an existing setting row keeps its value.
IF OBJECT_ID(N'dbo.UserSecondSteps', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserSecondSteps
    (
        Id               INT IDENTITY(1,1) NOT NULL,
        UserId           INT            NOT NULL,
        Method           NVARCHAR(16)   NOT NULL,
        SecretEnc        NVARCHAR(400)  NOT NULL,
        IsConfirmed      BIT            NOT NULL CONSTRAINT DF_UserSecondSteps_IsConfirmed DEFAULT (0),
        LastAcceptedStep BIGINT         NULL,
        CreatedAtUtc     DATETIME2(7)   NOT NULL CONSTRAINT DF_UserSecondSteps_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ConfirmedAtUtc   DATETIME2(7)   NULL,
        LastUsedAtUtc    DATETIME2(7)   NULL,
        CONSTRAINT PK_UserSecondSteps PRIMARY KEY (Id),
        CONSTRAINT UQ_UserSecondSteps_UserId_Method UNIQUE (UserId, Method),
        CONSTRAINT FK_UserSecondSteps_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.UserRecoveryCodes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserRecoveryCodes
    (
        Id           INT IDENTITY(1,1) NOT NULL,
        UserId       INT           NOT NULL,
        CodeHash     NVARCHAR(64)  NOT NULL,
        CreatedAtUtc DATETIME2(7)  NOT NULL CONSTRAINT DF_UserRecoveryCodes_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        UsedAtUtc    DATETIME2(7)  NULL,
        CONSTRAINT PK_UserRecoveryCodes PRIMARY KEY (Id),
        CONSTRAINT FK_UserRecoveryCodes_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_UserRecoveryCodes_UserId ON dbo.UserRecoveryCodes (UserId);
END
GO

-- The person's authenticator enrolment (none, unconfirmed or confirmed) and how many recovery codes are left.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_GetTotp
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT s.Id, s.SecretEnc, s.IsConfirmed, s.LastAcceptedStep, s.CreatedAtUtc, s.ConfirmedAtUtc, s.LastUsedAtUtc
      FROM dbo.UserSecondSteps s
     WHERE s.UserId = @userId AND s.Method = N'totp';
END
GO

-- Starts (or restarts) an enrolment: the secret is stored unconfirmed. A CONFIRMED enrolment is never
-- replaced this way — it is removed first, which is an action of its own with its own checks.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_BeginTotp
    @userId    INT,
    @secretEnc NVARCHAR(400)
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM dbo.UserSecondSteps WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 1)
    BEGIN
        SELECT CAST(0 AS INT) AS Affected;
        RETURN;
    END
    DELETE FROM dbo.UserSecondSteps WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 0;
    INSERT INTO dbo.UserSecondSteps (UserId, Method, SecretEnc, IsConfirmed) VALUES (@userId, N'totp', @secretEnc, 0);
    SELECT CAST(1 AS INT) AS Affected;
END
GO

-- The person proved one valid code: the enrolment is confirmed, and that code's time step is spent.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_ConfirmTotp
    @userId INT,
    @step   BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.UserSecondSteps
       SET IsConfirmed = 1, ConfirmedAtUtc = SYSUTCDATETIME(), LastAcceptedStep = @step, LastUsedAtUtc = SYSUTCDATETIME()
     WHERE UserId = @userId AND Method = N'totp' AND IsConfirmed = 0;
    SELECT @@ROWCOUNT AS Affected;
END
GO

-- Accepts a code of time step @step — once. Only a CONFIRMED enrolment answers, and only a step later
-- than the last accepted one: the same code presented again (or an older one) changes nothing and is
-- answered 0. One statement, so two requests carrying the same code cannot both be accepted.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_AcceptTotp
    @userId INT,
    @step   BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.UserSecondSteps
       SET LastAcceptedStep = @step, LastUsedAtUtc = SYSUTCDATETIME()
     WHERE UserId = @userId AND Method = N'totp'
       AND IsConfirmed = 1
       AND (LastAcceptedStep IS NULL OR LastAcceptedStep < @step);
    SELECT @@ROWCOUNT AS Affected;
END
GO

-- Removes the person's authenticator enrolment and, with it, the recovery codes that stood behind it.
CREATE OR ALTER PROCEDURE dbo.UserSecondStep_Remove
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @removed INT;
    DELETE FROM dbo.UserSecondSteps WHERE UserId = @userId;
    SET @removed = @@ROWCOUNT;
    DELETE FROM dbo.UserRecoveryCodes WHERE UserId = @userId;
    SELECT @removed AS Affected;
END
GO

-- A new set of recovery codes: the old ones die in the same statement block. @hashes is a JSON array of
-- the keyed digests (64 hex characters each) — never the codes.
CREATE OR ALTER PROCEDURE dbo.UserRecoveryCode_Replace
    @userId INT,
    @hashes NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM dbo.UserRecoveryCodes WHERE UserId = @userId;
    INSERT INTO dbo.UserRecoveryCodes (UserId, CodeHash)
    SELECT @userId, j.[value] FROM OPENJSON(@hashes) j WHERE LEN(j.[value]) = 64;
    SELECT @@ROWCOUNT AS Affected;
END
GO

CREATE OR ALTER PROCEDURE dbo.UserRecoveryCode_CountUnused
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) AS Unused FROM dbo.UserRecoveryCodes WHERE UserId = @userId AND UsedAtUtc IS NULL;
END
GO

-- Uses one recovery code — once. Compared binary: a digest is not text, and the database's
-- case-insensitive collation must not decide whether two match.
CREATE OR ALTER PROCEDURE dbo.UserRecoveryCode_Use
    @userId   INT,
    @codeHash NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE TOP (1) dbo.UserRecoveryCodes
       SET UsedAtUtc = SYSUTCDATETIME()
     WHERE UserId = @userId
       AND CodeHash COLLATE Latin1_General_BIN2 = @codeHash COLLATE Latin1_General_BIN2
       AND UsedAtUtc IS NULL;
    SELECT @@ROWCOUNT AS Affected;
END
GO

-- An administrator resets another user's second step (the Users page): the authenticator and the recovery
-- codes go, the delivered-code switch goes off, and no refresh token renews any more — together.
-- Answers 1 when the user exists, 0 otherwise.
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
    UPDATE dbo.RefreshTokens SET RevokedAtUtc = SYSUTCDATETIME() WHERE UserId = @userId AND RevokedAtUtc IS NULL;
    COMMIT;
    SELECT COUNT(*) FROM dbo.Users WHERE Id = @userId;
END
GO

-- Whose live challenge is this? Nothing is consumed. A spent, expired or exhausted one answers no row —
-- exactly like an unknown token.
CREATE OR ALTER PROCEDURE dbo.TwoFactorChallenge_Peek
    @token   NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP 1 UserId
      FROM dbo.TwoFactorCodes
     WHERE TwoFactorToken = @token
       AND IsUsed = 0
       AND ExpiresAtUtc > SYSUTCDATETIME()
       AND AttemptsRemaining > 0;
END
GO

-- Ends an attempt whose answer was checked outside the challenge row (an authenticator code, a recovery
-- code, an enrolment): @success = 1 consumes the challenge, 0 consumes one attempt. Answers like
-- TwoFactorChallenge_Redeem: Outcome 1 = verified, 2 = wrong (the account is named), 0 = nothing known.
CREATE OR ALTER PROCEDURE dbo.TwoFactorChallenge_Settle
    @token   NVARCHAR(64),
    @success BIT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now DATETIME2(7) = SYSUTCDATETIME();
    DECLARE @hit TABLE (UserId INT NOT NULL);

    IF @success = 1
        UPDATE dbo.TwoFactorCodes
           SET IsUsed = 1, UsedAtUtc = @now
        OUTPUT inserted.UserId INTO @hit (UserId)
         WHERE TwoFactorToken = @token
           AND IsUsed = 0 AND ExpiresAtUtc > @now AND AttemptsRemaining > 0;
    ELSE
        UPDATE dbo.TwoFactorCodes
           SET AttemptsRemaining = AttemptsRemaining - 1, AttemptCount = AttemptCount + 1
        OUTPUT inserted.UserId INTO @hit (UserId)
         WHERE TwoFactorToken = @token
           AND IsUsed = 0 AND ExpiresAtUtc > @now AND AttemptsRemaining > 0;

    IF EXISTS (SELECT 1 FROM @hit)
        SELECT TOP 1 CAST(CASE WHEN @success = 1 THEN 1 ELSE 2 END AS INT) AS Outcome, UserId FROM @hit;
    ELSE
        SELECT CAST(0 AS INT) AS Outcome, CAST(NULL AS INT) AS UserId;
END
GO

-- Puts a (new) sent code behind a live challenge: the person asked for the code by SMS or by e-mail.
-- @code is the keyed digest (64 characters), as in TwoFactorChallenge_Create.
CREATE OR ALTER PROCEDURE dbo.TwoFactorChallenge_SetCode
    @token   NVARCHAR(64),
    @code    NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @code IS NULL OR LEN(@code) <> 64
        THROW 51570, 'TwoFactorChallenge_SetCode: @code must be the 64-character digest, not the code.', 1;
    UPDATE dbo.TwoFactorCodes
       SET Code = @code
     WHERE TwoFactorToken = @token
       AND IsUsed = 0 AND ExpiresAtUtc > SYSUTCDATETIME() AND AttemptsRemaining > 0;
    SELECT @@ROWCOUNT AS Affected;
END
GO

INSERT INTO dbo.AppConfigurations ([Key], [Value], Category, ValueType, IsSecret, IsEncrypted, [Description], CreatedBy, UpdatedBy)
SELECT s.K, s.V, N'Security', N'0', s.Secret, s.Secret, s.D, N'seed', N'seed'
  FROM (VALUES
    (N'TwoFactor:Required', N'none', 0, N'Who must use a second step: none (whoever set one up), admins (the Admin role, or a role that may manage users or roles), all (everyone).'),
    (N'TwoFactor:Methods', N'totp,recovery,sms', 0, N'The second-step methods this app accepts, comma separated: totp (authenticator app), recovery (recovery codes), sms (the code this app delivers itself: Auth/TwoFactorCodeSender.cs).'),
    (N'TwoFactor:AdminFloor', N'remind', 0, N'enforce = an administrator cannot sign in without a second step; remind = they are taken to the Account security page after signing in.'),
    (N'TwoFactor:Issuer', N'Asdamir', 0, N'The name an authenticator app shows beside the account.')
  ) AS s(K, V, Secret, D)
 WHERE NOT EXISTS (SELECT 1 FROM dbo.AppConfigurations c WHERE c.[Key] = s.K);
GO

DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'SecondStep.Title', N'tr-TR', N'İkinci adım'),
    (N'SecondStep.Title', N'en-US', N'Second step'),
    (N'SecondStep.Title', N'ru-RU', N'Второй шаг'),
    (N'SecondStep.Prompt.totp', N'tr-TR', N'Telefonunuzdaki doğrulayıcı uygulamayı (Google Authenticator, Microsoft Authenticator vb.) açın ve bu hesap için görünen 6 haneli kodu girin.'),
    (N'SecondStep.Prompt.totp', N'en-US', N'Open the authenticator app on your phone (Google Authenticator, Microsoft Authenticator or similar) and enter the 6-digit code shown for this account.'),
    (N'SecondStep.Prompt.totp', N'ru-RU', N'Откройте на телефоне приложение-аутентификатор (Google Authenticator, Microsoft Authenticator и т. п.) и введите 6-значный код, показанный для этой учётной записи.'),
    (N'SecondStep.Prompt.sms', N'tr-TR', N'Telefonunuza gönderilen kodu girin.'),
    (N'SecondStep.Prompt.sms', N'en-US', N'Enter the code sent to your phone.'),
    (N'SecondStep.Prompt.sms', N'ru-RU', N'Введите код, отправленный на ваш телефон.'),
    (N'SecondStep.Prompt.email', N'tr-TR', N'E-posta adresinize gönderilen kodu girin.'),
    (N'SecondStep.Prompt.email', N'en-US', N'Enter the code sent to your e-mail address.'),
    (N'SecondStep.Prompt.email', N'ru-RU', N'Введите код, отправленный на вашу электронную почту.'),
    (N'SecondStep.Prompt.recovery', N'tr-TR', N'Kurtarma kodlarınızdan birini girin. Her kod bir kez çalışır.'),
    (N'SecondStep.Prompt.recovery', N'en-US', N'Enter one of your recovery codes. Each code works once.'),
    (N'SecondStep.Prompt.recovery', N'ru-RU', N'Введите один из резервных кодов. Каждый код действует один раз.'),
    (N'SecondStep.Code', N'tr-TR', N'Kod'),
    (N'SecondStep.Code', N'en-US', N'Code'),
    (N'SecondStep.Code', N'ru-RU', N'Код'),
    (N'SecondStep.CodeTotp', N'tr-TR', N'Telefondaki 6 haneli kod'),
    (N'SecondStep.CodeTotp', N'en-US', N'6-digit code on your phone'),
    (N'SecondStep.CodeTotp', N'ru-RU', N'6-значный код с телефона'),
    (N'SecondStep.Others.totp', N'tr-TR', N'Telefonunuza ulaşamıyor musunuz?'),
    (N'SecondStep.Others.totp', N'en-US', N'Can''t reach your phone?'),
    (N'SecondStep.Others.totp', N'ru-RU', N'Нет доступа к телефону?'),
    (N'SecondStep.Others', N'tr-TR', N'Başka bir yolla girmek ister misiniz?'),
    (N'SecondStep.Others', N'en-US', N'Want to sign in another way?'),
    (N'SecondStep.Others', N'ru-RU', N'Хотите войти другим способом?'),
    (N'SecondStep.RecoveryCode', N'tr-TR', N'Kurtarma kodu'),
    (N'SecondStep.RecoveryCode', N'en-US', N'Recovery code'),
    (N'SecondStep.RecoveryCode', N'ru-RU', N'Резервный код'),
    (N'SecondStep.Use.totp', N'tr-TR', N'Doğrulayıcı uygulamayı kullan'),
    (N'SecondStep.Use.totp', N'en-US', N'Use the authenticator app'),
    (N'SecondStep.Use.totp', N'ru-RU', N'Использовать приложение-аутентификатор'),
    (N'SecondStep.Use.sms', N'tr-TR', N'SMS ile kod gönder'),
    (N'SecondStep.Use.sms', N'en-US', N'Send a code by SMS'),
    (N'SecondStep.Use.sms', N'ru-RU', N'Отправить код по SMS'),
    (N'SecondStep.Use.email', N'tr-TR', N'E-posta ile kod gönder'),
    (N'SecondStep.Use.email', N'en-US', N'Send a code by e-mail'),
    (N'SecondStep.Use.email', N'ru-RU', N'Отправить код по электронной почте'),
    (N'SecondStep.Use.recovery', N'tr-TR', N'Kurtarma kodlarınızdan biriyle girin'),
    (N'SecondStep.Use.recovery', N'en-US', N'Sign in with one of your recovery codes'),
    (N'SecondStep.Use.recovery', N'ru-RU', N'Войти с одним из резервных кодов'),
    (N'SecondStep.Sent', N'tr-TR', N'Kod gönderildi.'),
    (N'SecondStep.Sent', N'en-US', N'A code was sent.'),
    (N'SecondStep.Sent', N'ru-RU', N'Код отправлен.'),
    (N'SecondStep.Verify', N'tr-TR', N'Doğrula'),
    (N'SecondStep.Verify', N'en-US', N'Verify'),
    (N'SecondStep.Verify', N'ru-RU', N'Подтвердить'),
    (N'SecondStep.ErrCode', N'tr-TR', N'Kod doğru değil ya da süresi doldu.'),
    (N'SecondStep.ErrCode', N'en-US', N'The code is not right or has expired.'),
    (N'SecondStep.ErrCode', N'ru-RU', N'Код неверен или срок его действия истёк.'),
    (N'SecondStep.Enrol.Title', N'tr-TR', N'Doğrulayıcı uygulama kurun'),
    (N'SecondStep.Enrol.Title', N'en-US', N'Set up an authenticator app'),
    (N'SecondStep.Enrol.Title', N'ru-RU', N'Настройте приложение-аутентификатор'),
    (N'SecondStep.Enrol.Why', N'tr-TR', N'Bu hesap için ikinci adım zorunlu. Devam etmek için bir doğrulayıcı uygulama kurun.'),
    (N'SecondStep.Enrol.Why', N'en-US', N'This account must use a second step. Set up an authenticator app to continue.'),
    (N'SecondStep.Enrol.Why', N'ru-RU', N'Для этой учётной записи второй шаг обязателен. Чтобы продолжить, настройте приложение-аутентификатор.'),
    (N'SecondStep.Enrol.Scan', N'tr-TR', N'Bu kodu bir doğrulayıcı uygulamayla (Google Authenticator, Microsoft Authenticator, 1Password vb.) okutun.'),
    (N'SecondStep.Enrol.Scan', N'en-US', N'Scan this code with an authenticator app (Google Authenticator, Microsoft Authenticator, 1Password and the like).'),
    (N'SecondStep.Enrol.Scan', N'ru-RU', N'Отсканируйте этот код приложением-аутентификатором (Google Authenticator, Microsoft Authenticator, 1Password и т. п.).'),
    (N'SecondStep.Enrol.Manual', N'tr-TR', N'Kodu okutamıyorsanız bu anahtarı uygulamaya elle yazın:'),
    (N'SecondStep.Enrol.Manual', N'en-US', N'If you cannot scan it, type this key into the app:'),
    (N'SecondStep.Enrol.Manual', N'ru-RU', N'Если отсканировать не удаётся, введите этот ключ в приложение вручную:'),
    (N'SecondStep.Enrol.Confirm', N'tr-TR', N'Sonra uygulamanın gösterdiği 6 haneli kodu girin.'),
    (N'SecondStep.Enrol.Confirm', N'en-US', N'Then enter the 6-digit code the app shows.'),
    (N'SecondStep.Enrol.Confirm', N'ru-RU', N'Затем введите 6-значный код, который показывает приложение.'),
    (N'SecondStep.Enrol.Submit', N'tr-TR', N'Onayla'),
    (N'SecondStep.Enrol.Submit', N'en-US', N'Confirm'),
    (N'SecondStep.Enrol.Submit', N'ru-RU', N'Подтвердить'),
    (N'SecondStep.Recovery.Title', N'tr-TR', N'Kurtarma kodlarınız'),
    (N'SecondStep.Recovery.Title', N'en-US', N'Your recovery codes'),
    (N'SecondStep.Recovery.Title', N'ru-RU', N'Ваши резервные коды'),
    (N'SecondStep.Recovery.Explain', N'tr-TR', N'Bu kodları güvenli bir yerde saklayın. Telefonunuzu kaybederseniz her biri bir kez giriş yapmanızı sağlar. Bir daha gösterilmeyecek.'),
    (N'SecondStep.Recovery.Explain', N'en-US', N'Keep these codes somewhere safe. If you lose your phone, each one signs you in once. They will not be shown again.'),
    (N'SecondStep.Recovery.Explain', N'ru-RU', N'Сохраните эти коды в надёжном месте. Если вы потеряете телефон, каждый из них позволит войти один раз. Больше они показаны не будут.'),
    (N'SecondStep.Recovery.Saved', N'tr-TR', N'Kodları kaydettim — devam et'),
    (N'SecondStep.Recovery.Saved', N'en-US', N'I saved the codes — continue'),
    (N'SecondStep.Recovery.Saved', N'ru-RU', N'Я сохранил коды — продолжить'),
    (N'SecondStep.SetupDue', N'tr-TR', N'Hesabınız yönetici yetkisi taşıyor ve ikinci adımı yok. Hesap güvenliği sayfasından bir doğrulayıcı uygulama kurun.'),
    (N'SecondStep.SetupDue', N'en-US', N'Your account has administrator rights and no second step. Set up an authenticator app on the Account security page.'),
    (N'SecondStep.SetupDue', N'ru-RU', N'У вашей учётной записи права администратора и нет второго шага. Настройте приложение-аутентификатор на странице «Безопасность аккаунта».'),
    (N'Menu.MySecurity', N'tr-TR', N'Hesap güvenliği'),
    (N'Menu.MySecurity', N'en-US', N'Account security'),
    (N'Menu.MySecurity', N'ru-RU', N'Безопасность аккаунта'),
    (N'Security.Title', N'tr-TR', N'Hesap güvenliği'),
    (N'Security.Title', N'en-US', N'Account security'),
    (N'Security.Title', N'ru-RU', N'Безопасность аккаунта'),
    (N'Security.Authenticator', N'tr-TR', N'Doğrulayıcı uygulama'),
    (N'Security.Authenticator', N'en-US', N'Authenticator app'),
    (N'Security.Authenticator', N'ru-RU', N'Приложение-аутентификатор'),
    (N'Security.On', N'tr-TR', N'Kurulu ({0})'),
    (N'Security.On', N'en-US', N'Set up ({0})'),
    (N'Security.On', N'ru-RU', N'Настроено ({0})'),
    (N'Security.Off', N'tr-TR', N'Kurulu değil'),
    (N'Security.Off', N'en-US', N'Not set up'),
    (N'Security.Off', N'ru-RU', N'Не настроено'),
    (N'Security.LastUsed', N'tr-TR', N'Son kullanım: {0}'),
    (N'Security.LastUsed', N'en-US', N'Last used: {0}'),
    (N'Security.LastUsed', N'ru-RU', N'Последнее использование: {0}'),
    (N'Security.Required', N'tr-TR', N'Hesabınız için ikinci adım zorunlu.'),
    (N'Security.Required', N'en-US', N'A second step is required of your account.'),
    (N'Security.Required', N'ru-RU', N'Для вашей учётной записи второй шаг обязателен.'),
    (N'Security.Optional', N'tr-TR', N'Hesabınız için ikinci adım isteğe bağlı; kurmanızı öneririz.'),
    (N'Security.Optional', N'en-US', N'A second step is optional for your account; we recommend setting one up.'),
    (N'Security.Optional', N'ru-RU', N'Второй шаг для вашей учётной записи необязателен; рекомендуем его настроить.'),
    (N'Security.Setup', N'tr-TR', N'Kur'),
    (N'Security.Setup', N'en-US', N'Set up'),
    (N'Security.Setup', N'ru-RU', N'Настроить'),
    (N'Security.Remove', N'tr-TR', N'Kaldır'),
    (N'Security.Remove', N'en-US', N'Remove'),
    (N'Security.Remove', N'ru-RU', N'Удалить'),
    (N'Security.RecoveryCodes', N'tr-TR', N'Kurtarma kodları'),
    (N'Security.RecoveryCodes', N'en-US', N'Recovery codes'),
    (N'Security.RecoveryCodes', N'ru-RU', N'Резервные коды'),
    (N'Security.RecoveryLeft', N'tr-TR', N'{0} kullanılmamış kod'),
    (N'Security.RecoveryLeft', N'en-US', N'{0} unused'),
    (N'Security.RecoveryLeft', N'ru-RU', N'Неиспользованных кодов: {0}'),
    (N'Security.Regenerate', N'tr-TR', N'Yeni kodlar üret'),
    (N'Security.Regenerate', N'en-US', N'New codes'),
    (N'Security.Regenerate', N'ru-RU', N'Создать новые коды'),
    (N'Security.CurrentPassword', N'tr-TR', N'Mevcut parola'),
    (N'Security.CurrentPassword', N'en-US', N'Current password'),
    (N'Security.CurrentPassword', N'ru-RU', N'Текущий пароль'),
    (N'Security.AuthCode', N'tr-TR', N'Doğrulayıcı kodu'),
    (N'Security.AuthCode', N'en-US', N'Authenticator code'),
    (N'Security.AuthCode', N'ru-RU', N'Код из приложения'),
    (N'Security.ConfirmIdentity', N'tr-TR', N'Siz olduğunuzu doğrulayın: mevcut parolanızı ya da uygulamadaki kodu girin.'),
    (N'Security.ConfirmIdentity', N'en-US', N'Confirm it is you: give your current password or a code from the app.'),
    (N'Security.ConfirmIdentity', N'ru-RU', N'Подтвердите, что это вы: введите текущий пароль или код из приложения.'),
    (N'Security.ConfirmPassword', N'tr-TR', N'Siz olduğunuzu doğrulayın: mevcut parolanızı girin.'),
    (N'Security.ConfirmPassword', N'en-US', N'Confirm it is you: give your current password.'),
    (N'Security.ConfirmPassword', N'ru-RU', N'Подтвердите, что это вы: введите текущий пароль.'),
    (N'Security.Continue', N'tr-TR', N'Devam'),
    (N'Security.Continue', N'en-US', N'Continue'),
    (N'Security.Continue', N'ru-RU', N'Продолжить'),
    (N'Security.Done', N'tr-TR', N'Doğrulayıcı uygulama kuruldu.'),
    (N'Security.Done', N'en-US', N'The authenticator app is set up.'),
    (N'Security.Done', N'ru-RU', N'Приложение-аутентификатор настроено.'),
    (N'Security.Removed', N'tr-TR', N'Doğrulayıcı uygulama kaldırıldı.'),
    (N'Security.Removed', N'en-US', N'The authenticator app was removed.'),
    (N'Security.Removed', N'ru-RU', N'Приложение-аутентификатор удалено.'),
    (N'Security.SmsOnFile', N'tr-TR', N'Hesabınız için SMS ile kod bir yönetici tarafından açılmış.'),
    (N'Security.SmsOnFile', N'en-US', N'A code by SMS is switched on for your account by an administrator.'),
    (N'Security.SmsOnFile', N'ru-RU', N'Код по SMS для вашей учётной записи включён администратором.'),
    (N'Security.Close', N'tr-TR', N'Kapat'),
    (N'Security.Close', N'en-US', N'Close'),
    (N'Security.Close', N'ru-RU', N'Закрыть'),
    (N'Users.ResetSecondStep', N'tr-TR', N'İkinci adımı sıfırla'),
    (N'Users.ResetSecondStep', N'en-US', N'Reset second step'),
    (N'Users.ResetSecondStep', N'ru-RU', N'Сбросить второй шаг'),
    (N'Users.ResetSecondStep.Confirm', N'tr-TR', N'{0} için doğrulayıcı uygulama ve kurtarma kodları kaldırılsın, bütün oturumları sonlandırılsın mı?'),
    (N'Users.ResetSecondStep.Confirm', N'en-US', N'Remove the authenticator app and recovery codes of {0} and end all their sessions?'),
    (N'Users.ResetSecondStep.Confirm', N'ru-RU', N'Удалить приложение-аутентификатор и резервные коды пользователя {0} и завершить все его сеансы?'),
    (N'Users.ResetSecondStep.Done', N'tr-TR', N'İkinci adım sıfırlandı, oturumlar sonlandırıldı.'),
    (N'Users.ResetSecondStep.Done', N'en-US', N'The second step was reset and the sessions were ended.'),
    (N'Users.ResetSecondStep.Done', N'ru-RU', N'Второй шаг сброшен, сеансы завершены.'),
    (N'error.auth.reauth_failed', N'tr-TR', N'Parola ya da kod doğru değil.'),
    (N'error.auth.reauth_failed', N'en-US', N'The password or the code is not right.'),
    (N'error.auth.reauth_failed', N'ru-RU', N'Пароль или код неверен.'),
    (N'error.auth.second_step_exists', N'tr-TR', N'Bir doğrulayıcı uygulama zaten kurulu. Başkasını kurmak için önce onu kaldırın.'),
    (N'error.auth.second_step_exists', N'en-US', N'An authenticator app is already set up. Remove it first to set up another.'),
    (N'error.auth.second_step_exists', N'ru-RU', N'Приложение-аутентификатор уже настроено. Чтобы настроить другое, сначала удалите его.'),
    (N'error.auth.second_step_code_invalid', N'tr-TR', N'Kod doğru değil. Telefonunuzun saatini kontrol edip bir sonraki kodu deneyin.'),
    (N'error.auth.second_step_code_invalid', N'en-US', N'The code is not right. Check the time on your phone and try the next code.'),
    (N'error.auth.second_step_code_invalid', N'ru-RU', N'Код неверен. Проверьте время на телефоне и попробуйте следующий код.'),
    (N'error.auth.second_step_missing', N'tr-TR', N'Kurulu bir doğrulayıcı uygulama yok.'),
    (N'error.auth.second_step_missing', N'en-US', N'No authenticator app is set up.'),
    (N'error.auth.second_step_missing', N'ru-RU', N'Приложение-аутентификатор не настроено.'),
    (N'error.auth.second_step_required', N'tr-TR', N'Hesabınız için ikinci adım zorunlu olduğundan doğrulayıcı uygulama kaldırılamaz.'),
    (N'error.auth.second_step_required', N'en-US', N'A second step is required of your account, so the authenticator app cannot be removed.'),
    (N'error.auth.second_step_required', N'ru-RU', N'Для вашей учётной записи второй шаг обязателен, поэтому приложение-аутентификатор удалить нельзя.'),
    (N'AppAdmin.Act.ResetSecondStep', N'tr-TR', N'İkinci adımı sıfırla'),
    (N'AppAdmin.Act.ResetSecondStep', N'en-US', N'Reset second step'),
    (N'AppAdmin.Act.ResetSecondStep', N'ru-RU', N'Сбросить второй шаг'),
    (N'AppAdmin.Confirm.ResetSecondStep', N'tr-TR', N'{0} kullanıcısının doğrulayıcı uygulaması ve kurtarma kodları kaldırılacak, bütün oturumları sona erecek. Kullanıcı bir sonraki girişten sonra yenisini kurabilir.'),
    (N'AppAdmin.Confirm.ResetSecondStep', N'en-US', N'The authenticator app and the recovery codes of {0} are removed and every session of theirs ends. They can set up a new one after signing in again.'),
    (N'AppAdmin.Confirm.ResetSecondStep', N'ru-RU', N'Приложение-аутентификатор и резервные коды {0} будут удалены, все сеансы завершены. После следующего входа можно настроить новое.'),
    (N'AppAdmin.Done.SecondStepReset', N'tr-TR', N'İkinci adım sıfırlandı; kullanıcının oturumları sonlandırıldı.'),
    (N'AppAdmin.Done.SecondStepReset', N'en-US', N'The second step was reset; the user''s sessions were ended.'),
    (N'AppAdmin.Done.SecondStepReset', N'ru-RU', N'Второй шаг сброшен; сеансы пользователя завершены.'),
    (N'error.user.second_step_reset_self', N'tr-TR', N'Kendi ikinci adımınız Hesap güvenliği sayfasından değiştirilir.'),
    (N'error.user.second_step_reset_self', N'en-US', N'Your own second step is changed on the Account security page.'),
    (N'error.user.second_step_reset_self', N'ru-RU', N'Свой второй шаг меняют на странице «Безопасность аккаунта».'),
    (N'error.user.second_step_reset_platform_only', N'tr-TR', N'Bu kişi başka yerlerde de giriş yapıyor; ikinci adımını yalnızca platform yöneticisi sıfırlayabilir.'),
    (N'error.user.second_step_reset_platform_only', N'en-US', N'This person also signs in elsewhere; only a platform administrator can reset their second step.'),
    (N'error.user.second_step_reset_platform_only', N'ru-RU', N'Этот человек входит и в другие приложения; сбросить его второй шаг может только администратор платформы.');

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
