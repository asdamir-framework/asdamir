-- A password somebody else chose is changed at the first sign-in (Asdamir Tools).
-- Free mode: everything is in this app's OWN database.
--
-- A password somebody else chose (a user added by a script, with dbo.Users.ForcePasswordChange = 1) opens nothing but
-- the page where the person chooses their own. It is cleared by the person's own change (dbo.User_ChangePassword).
--
-- An app generated before this file existed adds it to its db/migrations and runs `asdamir db apply` BEFORE the new
-- Gateway starts. Running it again changes nothing.
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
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
    (N'App.ChangePw.Required', N'ru-RU', N'Ваш пароль задал администратор. Чтобы продолжить, задайте собственный пароль.');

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
