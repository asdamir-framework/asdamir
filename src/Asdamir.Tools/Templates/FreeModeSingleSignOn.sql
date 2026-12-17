-- Single sign-on for this app (Asdamir Tools 2.37.0): sign in through the organization's identity provider —
-- Microsoft Entra ID, ADFS in front of an on-premises Active Directory, or any OpenID Connect provider.
--
--   Authentication:Mode            Forms (seeded; e-mail and password) · Sso · Both
--   Authentication:Sso:*           the provider: authority, client id, encrypted client secret, this app's return
--                                  address (https://<this-app>/signin-sso), scopes, the matched claim, button text
--   dbo.UserExternalLogins         a local user linked to the provider's (issuer, subject); first by the claim
--                                  matched to the user's e-mail, then by the link. Nobody is created.
--
-- In Sso mode a password opens the app only for a user with the Admin role (the way back in when the provider
-- cannot be reached). The Gateway reads these settings from this table; a change applies at its next settings read.
-- An app generated before Tools 2.37.0 adds this file to its db/migrations and runs `asdamir db apply`.
-- Idempotent: every object is guarded; an existing setting row keeps its value.

IF OBJECT_ID(N'[dbo].[UserExternalLogins]', N'U') IS NULL
    CREATE TABLE [dbo].[UserExternalLogins](
        [Id]            [int] IDENTITY(1,1) NOT NULL CONSTRAINT [PK_UserExternalLogins] PRIMARY KEY CLUSTERED,
        [UserId]        [int] NOT NULL CONSTRAINT [FK_UserExternalLogins_Users] REFERENCES [dbo].[Users] ([Id]) ON DELETE CASCADE,
        [Issuer]        [nvarchar](400) NOT NULL,
        [Subject]       [nvarchar](256) NOT NULL,
        [CreatedAtUtc]  [datetime2](7) NOT NULL CONSTRAINT [DF_UserExternalLogins_Created] DEFAULT (SYSUTCDATETIME()),
        [LastSignInUtc] [datetime2](7) NULL,
        CONSTRAINT [UQ_UserExternalLogins_Issuer_Subject] UNIQUE ([Issuer], [Subject])
    );
GO

CREATE OR ALTER PROCEDURE [dbo].[ExternalLogin_Find]
    @issuer  NVARCHAR(400),
    @subject NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.UserExternalLogins SET [LastSignInUtc] = SYSUTCDATETIME() WHERE [Issuer] = @issuer AND [Subject] = @subject;
    SELECT [UserId] FROM dbo.UserExternalLogins WHERE [Issuer] = @issuer AND [Subject] = @subject;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[ExternalLogin_Link]
    @userId  INT,
    @issuer  NVARCHAR(400),
    @subject NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.UserExternalLogins ([UserId], [Issuer], [Subject], [LastSignInUtc])
    SELECT @userId, @issuer, @subject, SYSUTCDATETIME()
     WHERE NOT EXISTS (SELECT 1 FROM dbo.UserExternalLogins WITH (UPDLOCK, HOLDLOCK) WHERE [Issuer] = @issuer AND [Subject] = @subject);
    SELECT [UserId] FROM dbo.UserExternalLogins WHERE [Issuer] = @issuer AND [Subject] = @subject;
END
GO

INSERT INTO dbo.AppConfigurations ([Key], [Value], Category, ValueType, IsSecret, IsEncrypted, [Description], CreatedBy, UpdatedBy)
SELECT s.K, s.V, N'Authentication', N'0', s.Secret, s.Secret, s.D, N'seed', N'seed'
  FROM (VALUES
    (N'Authentication:Mode', N'Forms', 0, N'How users sign in: Forms (e-mail and password), Sso (only the identity provider; a user with the Admin role may still use a password) or Both.'),
    (N'Authentication:Sso:DisplayName', N'', 0, N'The text of the single sign-on button, e.g. "Company account".'),
    (N'Authentication:Sso:Authority', N'', 0, N'The identity provider''s issuer address, e.g. https://login.microsoftonline.com/<tenant-id>/v2.0 (Entra ID) or https://adfs.example.com/adfs.'),
    (N'Authentication:Sso:ClientId', N'', 0, N'This app''s application (client) id at the identity provider.'),
    (N'Authentication:Sso:ClientSecret', N'', 1, N'This app''s client secret at the identity provider. Kept encrypted. Empty for a public client.'),
    (N'Authentication:Sso:RedirectUri', N'', 0, N'This app''s return address, registered at the provider exactly as written: https://<app-address>/signin-sso.'),
    (N'Authentication:Sso:Scopes', N'openid profile email', 0, N'Scopes asked of the provider, separated by spaces; must include openid.'),
    (N'Authentication:Sso:UserClaim', N'preferred_username', 0, N'The claim matched to a user''s e-mail on first sign-in: preferred_username, upn or email.')
  ) AS s(K, V, Secret, D)
 WHERE NOT EXISTS (SELECT 1 FROM dbo.AppConfigurations c WHERE c.[Key] = s.K);
GO

DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'App.Login.Sso.Button', N'tr-TR', N'{0} ile giriş yap'),
    (N'App.Login.Sso.Button', N'en-US', N'Sign in with {0}'),
    (N'App.Login.Sso.Button', N'ru-RU', N'Войти через {0}'),
    (N'App.Login.Sso.ButtonPlain', N'tr-TR', N'Kurumsal hesapla giriş yap'),
    (N'App.Login.Sso.ButtonPlain', N'en-US', N'Sign in with your organization account'),
    (N'App.Login.Sso.ButtonPlain', N'ru-RU', N'Войти с корпоративной учётной записью'),
    (N'App.Login.Sso.Or', N'tr-TR', N'ya da'),
    (N'App.Login.Sso.Or', N'en-US', N'or'),
    (N'App.Login.Sso.Or', N'ru-RU', N'или'),
    (N'App.Login.Sso.Failed', N'tr-TR', N'Kurumsal hesapla giriş tamamlanamadı. Tekrar deneyin.'),
    (N'App.Login.Sso.Failed', N'en-US', N'Signing in with your organization account did not complete. Try again.'),
    (N'App.Login.Sso.Failed', N'ru-RU', N'Вход с корпоративной учётной записью не завершён. Попробуйте ещё раз.'),
    (N'App.Login.Sso.NotLinked', N'tr-TR', N'Bu kurumsal hesap bu uygulamanın bir kullanıcısıyla eşleşmedi. Yöneticinize başvurun.'),
    (N'App.Login.Sso.NotLinked', N'en-US', N'This organization account matches no user of this app. Ask your administrator.'),
    (N'App.Login.Sso.NotLinked', N'ru-RU', N'Эта корпоративная учётная запись не соответствует ни одному пользователю приложения. Обратитесь к администратору.'),
    (N'App.Login.Sso.Locked', N'tr-TR', N'Bu hesap geçici olarak kilitli.'),
    (N'App.Login.Sso.Locked', N'en-US', N'This account is temporarily locked.'),
    (N'App.Login.Sso.Locked', N'ru-RU', N'Эта учётная запись временно заблокирована.'),
    (N'App.Login.Sso.FormsOff', N'tr-TR', N'Bu uygulamada parolayla giriş kapalı. Kurumsal hesabınızla giriş yapın.'),
    (N'App.Login.Sso.FormsOff', N'en-US', N'Signing in with a password is turned off here. Sign in with your organization account.'),
    (N'App.Login.Sso.FormsOff', N'ru-RU', N'Вход по паролю здесь отключён. Войдите с корпоративной учётной записью.'),
    (N'error.auth.forms_disabled', N'tr-TR', N'Bu konsolda parolayla giriş kapalı. Kurumsal hesabınızla giriş yapın.'),
    (N'error.auth.forms_disabled', N'en-US', N'Signing in with a password is turned off here. Sign in with your organization account.'),
    (N'error.auth.forms_disabled', N'ru-RU', N'Вход по паролю здесь отключён. Войдите с корпоративной учётной записью.'),
    (N'error.sso.not_configured', N'tr-TR', N'Kurumsal hesapla giriş yapılandırılmamış.'),
    (N'error.sso.not_configured', N'en-US', N'Signing in with an organization account is not set up.'),
    (N'error.sso.not_configured', N'ru-RU', N'Вход с корпоративной учётной записью не настроен.'),
    (N'error.sso.provider_unreachable', N'tr-TR', N'Kimlik sağlayıcıya ulaşılamadı. Biraz sonra tekrar deneyin.'),
    (N'error.sso.provider_unreachable', N'en-US', N'The identity provider could not be reached. Try again shortly.'),
    (N'error.sso.provider_unreachable', N'ru-RU', N'Поставщик удостоверений недоступен. Повторите попытку позже.'),
    (N'error.sso.token_exchange_failed', N'tr-TR', N'Kimlik sağlayıcı girişi onaylamadı. Tekrar deneyin.'),
    (N'error.sso.token_exchange_failed', N'en-US', N'The identity provider did not confirm the sign-in. Try again.'),
    (N'error.sso.token_exchange_failed', N'ru-RU', N'Поставщик удостоверений не подтвердил вход. Повторите попытку.'),
    (N'error.sso.id_token_invalid', N'tr-TR', N'Kimlik sağlayıcının yanıtı doğrulanamadı.'),
    (N'error.sso.id_token_invalid', N'en-US', N'The identity provider''s answer could not be verified.'),
    (N'error.sso.id_token_invalid', N'ru-RU', N'Ответ поставщика удостоверений не прошёл проверку.'),
    (N'error.sso.nonce_mismatch', N'tr-TR', N'Bu yanıt bu girişe ait değil. Tekrar deneyin.'),
    (N'error.sso.nonce_mismatch', N'en-US', N'That answer does not belong to this sign-in. Try again.'),
    (N'error.sso.nonce_mismatch', N'ru-RU', N'Этот ответ не относится к данному входу. Повторите попытку.'),
    (N'error.sso.request_invalid', N'tr-TR', N'Giriş isteği eksik.'),
    (N'error.sso.request_invalid', N'en-US', N'The sign-in request is incomplete.'),
    (N'error.sso.request_invalid', N'ru-RU', N'Запрос на вход неполный.'),
    (N'error.sso.account_not_linked', N'tr-TR', N'Bu kurumsal hesap bir operatörle eşleşmedi. Yöneticinizden hesabınızın e-posta adresini kontrol etmesini isteyin.'),
    (N'error.sso.account_not_linked', N'en-US', N'This organization account matches no operator. Ask your administrator to check your account''s e-mail address.'),
    (N'error.sso.account_not_linked', N'ru-RU', N'Эта корпоративная учётная запись не соответствует ни одному оператору. Попросите администратора проверить e-mail вашей учётной записи.'),
    (N'error.sso.account_locked', N'tr-TR', N'Bu hesap geçici olarak kilitli.'),
    (N'error.sso.account_locked', N'en-US', N'This account is temporarily locked.'),
    (N'error.sso.account_locked', N'ru-RU', N'Эта учётная запись временно заблокирована.');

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
