-- A password somebody else chose, the last administrator, and who has to do something about it (Asdamir Tools).
-- Free mode: everything is in this app's OWN database.
--
-- 1. A password an administrator sets (a new user's first one, or a temporary one) opens nothing but the page where the
--    person chooses their own. dbo.Users.ForcePasswordChange says so; it is cleared by the person's own change
--    (dbo.User_ChangePassword). Passwords set before this script are left as they are.
-- 2. The app is never left without an administrator, also when two changes run at the same moment: the Gateway counts
--    the administrators inside the change's transaction, before it and after it, under the lock every change of a role
--    or a person takes.
--
-- An app generated before this file existed adds it to its db/migrations and runs `asdamir db apply` BEFORE the new
-- Gateway starts. Running it again changes nothing.
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 0 = the e-mail is already in use. @mustChange: the password was chosen by somebody else.
CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_Create
    @email        NVARCHAR(256),
    @name         NVARCHAR(100),
    @passwordHash NVARCHAR(500),
    @phoneNumber  NVARCHAR(20) = NULL,
    @mustChange   BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.Users (Email, Name, PasswordHash, IsActive, IsTwoFactorEnabled, ForcePasswordChange, PhoneNumber)
    SELECT @email, @name, @passwordHash, 1, 0, @mustChange, @phoneNumber
     WHERE NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = @email);
    IF @@ROWCOUNT = 0 SELECT CAST(0 AS INT);
    ELSE SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

-- The lock is cleared, every session of the user ends, and the person chooses their own at the next sign-in.
-- @mustChange = 0: the administrator set their own.
CREATE OR ALTER PROCEDURE dbo.AppAdmin_User_SetPassword
    @userId     INT,
    @newHash    NVARCHAR(500),
    @mustChange BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @rows INT;
    BEGIN TRAN;
    UPDATE dbo.Users
       SET PasswordHash = @newHash, ForcePasswordChange = @mustChange, FailedLoginCount = 0, LockedUntilUtc = NULL, UpdatedAt = SYSUTCDATETIME()
     WHERE Id = @userId;
    SET @rows = @@ROWCOUNT;
    EXEC dbo.User_EndSessions @userId = @userId;
    COMMIT;
    SELECT @rows;
END
GO

-- Asked after a right password (and the second step): 1 = nothing is opened before the person chose their own.
CREATE OR ALTER PROCEDURE dbo.User_PasswordChangeDue
    @userId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT CAST(COUNT(*) AS INT) FROM dbo.Users WHERE Id = @userId AND ForcePasswordChange = 1;
END
GO

-- How many administrators the app has (users.manage AND roles.manage in force, through one or several roles), and how
-- many of the two @actorId has. Called inside a change's transaction, before and after it: it takes the lock of
-- dbo.Authority_Require first, so what it counted is still true when the change is committed.
CREATE OR ALTER PROCEDURE dbo.AppAdmin_Administrators
    @actorId INT
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT = 0 THROW 50309, N'administrators.no_transaction: the count is for a change that is being made.', 1;
    DECLARE @got INT;
    EXEC @got = sp_getapplock @Resource = N'separation', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
    IF @got < 0 THROW 50304, N'separation.busy: another change of the roles did not finish in time.', 1;

    SELECT CAST((SELECT COUNT(*) FROM (SELECT UserId FROM dbo.AuthorityHoldings
                                        WHERE InForce = 1 AND PermissionCode IN (N'users.manage', N'roles.manage')
                                        GROUP BY UserId HAVING COUNT(DISTINCT PermissionCode) = 2) a) AS INT) AS Administrators,
           CAST((SELECT COUNT(DISTINCT PermissionCode) FROM dbo.AuthorityHoldings
                  WHERE UserId = @actorId AND InForce = 1 AND PermissionCode IN (N'users.manage', N'roles.manage')) AS INT) AS Mine;
END
GO

-- The texts, through dbo.LocalizationResource_UpsertValue; one the app already has is left as it is.
DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'error.auth.password_change_required', N'tr-TR', N'Parolanızı bir yönetici belirledi. Devam etmek için önce kendi parolanızı belirleyin.'),
    (N'error.auth.password_change_required', N'en-US', N'An administrator set your password. Choose your own password first to go on.'),
    (N'error.auth.password_change_required', N'ru-RU', N'Ваш пароль задал администратор. Чтобы продолжить, сначала задайте собственный пароль.'),
    (N'error.password.same_as_current', N'tr-TR', N'Yeni parola, yöneticinin belirlediğinden farklı olmalı.'),
    (N'error.password.same_as_current', N'en-US', N'The new password must be different from the one the administrator set.'),
    (N'error.password.same_as_current', N'ru-RU', N'Новый пароль должен отличаться от заданного администратором.'),
    (N'error.auth.second_step_unreadable', N'tr-TR', N'Doğrulayıcı uygulamanızın kaydı bu sunucuda okunamıyor. Bir kurtarma kodu kullanın ya da yöneticinizden ikinci adımınızı sıfırlamasını isteyin.'),
    (N'error.auth.second_step_unreadable', N'en-US', N'Your authenticator app''s registration cannot be read on this server. Use a recovery code, or ask an administrator to reset your second step.'),
    (N'error.auth.second_step_unreadable', N'ru-RU', N'Регистрация вашего приложения-аутентификатора не читается на этом сервере. Используйте код восстановления или попросите администратора сбросить второй шаг.'),
    (N'App.ChangePw.Required', N'tr-TR', N'Parolanızı bir yönetici belirledi. Devam etmek için kendi parolanızı belirleyin.'),
    (N'App.ChangePw.Required', N'en-US', N'An administrator set your password. Choose your own password to go on.'),
    (N'App.ChangePw.Required', N'ru-RU', N'Ваш пароль задал администратор. Чтобы продолжить, задайте собственный пароль.'),
    (N'AppAdmin.User.PasswordOnce', N'tr-TR', N'Kullanıcı bu parolayla giriş yapar ve ilk girişte kendi parolasını belirlemesi istenir.'),
    (N'AppAdmin.User.PasswordOnce', N'en-US', N'The user signs in with this password and is asked to choose their own at the first sign-in.'),
    (N'AppAdmin.User.PasswordOnce', N'ru-RU', N'Пользователь входит с этим паролем, и при первом входе ему предлагается задать собственный.');

DECLARE @Key NVARCHAR(200), @Culture NVARCHAR(20), @Value NVARCHAR(MAX);
DECLARE seed_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.[Key], s.[Culture], s.[Value] FROM @Seed s
     WHERE NOT EXISTS (SELECT 1 FROM dbo.LocalizationResource x WHERE x.[Key] = s.[Key] AND x.[Culture] = s.[Culture]);
OPEN seed_cur;
FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC dbo.LocalizationResource_UpsertValue @key = @Key, @category = N'AppShell', @culture = @Culture, @value = @Value, @updatedBy = N'onboarding';
    FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
END
CLOSE seed_cur;
DEALLOCATE seed_cur;
GO
