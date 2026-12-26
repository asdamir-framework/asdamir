-- Texts of the app's shell: the theme, language and dark-mode buttons, the error bar, the "access denied" and
-- "page not found" pages, "too many attempts" on the sign-in page (tr-TR / en-US / ru-RU).
--
-- A text the app already has is left as it is, so an app that translated its own keeps them.
DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'App.Shell.DarkMode', N'tr-TR', N'Koyu mod'),
    (N'App.Shell.DarkMode', N'en-US', N'Dark mode'),
    (N'App.Shell.DarkMode', N'ru-RU', N'Тёмный режим'),
    (N'App.Shell.LightMode', N'tr-TR', N'Açık mod'),
    (N'App.Shell.LightMode', N'en-US', N'Light mode'),
    (N'App.Shell.LightMode', N'ru-RU', N'Светлый режим'),
    (N'App.Shell.Theme', N'tr-TR', N'Tema'),
    (N'App.Shell.Theme', N'en-US', N'Theme'),
    (N'App.Shell.Theme', N'ru-RU', N'Тема'),
    (N'App.Shell.Language', N'tr-TR', N'Dil'),
    (N'App.Shell.Language', N'en-US', N'Language'),
    (N'App.Shell.Language', N'ru-RU', N'Язык'),
    (N'App.Shell.Error', N'tr-TR', N'Bir hata oluştu.'),
    (N'App.Shell.Error', N'en-US', N'An error has occurred.'),
    (N'App.Shell.Error', N'ru-RU', N'Произошла ошибка.'),
    (N'App.Shell.Reload', N'tr-TR', N'Yeniden yükle'),
    (N'App.Shell.Reload', N'en-US', N'Reload'),
    (N'App.Shell.Reload', N'ru-RU', N'Перезагрузить'),
    (N'App.Shell.BackHome', N'tr-TR', N'Ana sayfaya dön'),
    (N'App.Shell.BackHome', N'en-US', N'Back to home'),
    (N'App.Shell.BackHome', N'ru-RU', N'На главную'),
    (N'App.Denied.Title', N'tr-TR', N'Erişim reddedildi'),
    (N'App.Denied.Title', N'en-US', N'Access denied'),
    (N'App.Denied.Title', N'ru-RU', N'Доступ запрещён'),
    (N'App.Denied.Body', N'tr-TR', N'Hesabınızın bu sayfayı görme yetkisi yok. Bunun bir hata olduğunu düşünüyorsanız yöneticinizden gerekli yetkiyi isteyin.'),
    (N'App.Denied.Body', N'en-US', N'Your account does not have permission to see this page. If you think that is wrong, ask your administrator for the missing permission.'),
    (N'App.Denied.Body', N'ru-RU', N'У вашей учётной записи нет прав на просмотр этой страницы. Если это ошибка, попросите администратора выдать нужное право.'),
    (N'App.NotFound.Title', N'tr-TR', N'Sayfa bulunamadı'),
    (N'App.NotFound.Title', N'en-US', N'Page not found'),
    (N'App.NotFound.Title', N'ru-RU', N'Страница не найдена'),
    (N'App.NotFound.Body', N'tr-TR', N'Aradığınız sayfa yok ya da taşınmış. Adresi kontrol edin.'),
    (N'App.NotFound.Body', N'en-US', N'The page you are looking for does not exist or has moved. Check the address.'),
    (N'App.NotFound.Body', N'ru-RU', N'Страница, которую вы ищете, не существует или была перемещена. Проверьте адрес.'),
    (N'App.Login.TooMany', N'tr-TR', N'Çok fazla deneme yapıldı. Lütfen bir dakika bekleyip yeniden deneyin.'),
    (N'App.Login.TooMany', N'en-US', N'Too many attempts. Please wait a minute and try again.'),
    (N'App.Login.TooMany', N'ru-RU', N'Слишком много попыток. Подождите минуту и повторите.'),
    (N'TimeZone.Note', N'tr-TR', N'Saatler: {0}'),
    (N'TimeZone.Note', N'en-US', N'Times: {0}'),
    (N'TimeZone.Note', N'ru-RU', N'Время: {0}');

DECLARE @Key NVARCHAR(200), @Culture NVARCHAR(20), @Value NVARCHAR(MAX), @added INT = 0;
DECLARE seed_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.[Key], s.[Culture], s.[Value] FROM @Seed s
     WHERE NOT EXISTS (SELECT 1 FROM dbo.LocalizationResource r WHERE r.[Key] = s.[Key] AND r.[Culture] = s.[Culture]);
OPEN seed_cur;
FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC dbo.LocalizationResource_UpsertValue
        @key = @Key, @category = N'AppShell', @culture = @Culture, @value = @Value, @updatedBy = N'onboarding';
    SET @added += 1;
    FETCH NEXT FROM seed_cur INTO @Key, @Culture, @Value;
END
CLOSE seed_cur; DEALLOCATE seed_cur;
PRINT CONCAT(@added, N' text(s) added; a text the app already had was left as it is.');
GO
