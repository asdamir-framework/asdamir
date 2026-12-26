-- Access to this app is given by its ROLES: a user who holds no active role does not sign in — not with a
-- password, not with the second step, not by renewing a session, not by single sign-on. The refusal of a
-- password sign-in is the same as for a wrong password. (A commercial app follows the same rule centrally.)
--
--   User_HasActiveRole   the one question every way in asks
--   texts                the no-access sentence of single sign-on; "choose at least one role" when adding a user
--
-- In an app that already has users: it prints the active users who hold no active role — they cannot sign in
-- until a role is given to them on the Users page. Nothing else about anyone changes.
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[User_HasActiveRole]
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT CASE WHEN EXISTS (
        SELECT 1 FROM dbo.UserRoles ur
          JOIN dbo.Roles r ON r.Id = ur.RoleId
          JOIN dbo.Users u ON u.Id = ur.UserId
         WHERE ur.UserId = @UserId AND r.IsActive = 1 AND u.IsActive = 1) THEN 1 ELSE 0 END;
END
GO

DECLARE @email NVARCHAR(256);
DECLARE out_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT u.Email FROM dbo.Users u
     WHERE u.IsActive = 1
       AND NOT EXISTS (SELECT 1 FROM dbo.UserRoles ur JOIN dbo.Roles r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.IsActive = 1)
     ORDER BY u.Email;
OPEN out_cur;
FETCH NEXT FROM out_cur INTO @email;
WHILE @@FETCH_STATUS = 0
BEGIN
    PRINT N'No active role, so no sign-in until a role is given: ' + @email;
    FETCH NEXT FROM out_cur INTO @email;
END
CLOSE out_cur; DEALLOCATE out_cur;
GO

DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'App.Login.Sso.NotLinked', N'tr-TR', N'Bu uygulamaya erişiminiz yok. Erişim için uygulamanın yöneticisine başvurun.'),
    (N'App.Login.Sso.NotLinked', N'en-US', N'You have no access to this application. Ask its administrator to give you access.'),
    (N'App.Login.Sso.NotLinked', N'ru-RU', N'У вас нет доступа к этому приложению. Обратитесь к его администратору.'),
    (N'error.sso.account_not_linked', N'tr-TR', N'Bu uygulamaya erişiminiz yok. Erişim için uygulamanın yöneticisine başvurun.'),
    (N'error.sso.account_not_linked', N'en-US', N'You have no access to this application. Ask its administrator to give you access.'),
    (N'error.sso.account_not_linked', N'ru-RU', N'У вас нет доступа к этому приложению. Обратитесь к его администратору.'),
    (N'error.membership.role_required', N'tr-TR', N'En az bir rol seçin: bir uygulamaya erişim rolleriyle verilir.'),
    (N'error.membership.role_required', N'en-US', N'Choose at least one role: access to an app is given by its roles.'),
    (N'error.membership.role_required', N'ru-RU', N'Выберите хотя бы одну роль: доступ к приложению даётся ролями.');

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
