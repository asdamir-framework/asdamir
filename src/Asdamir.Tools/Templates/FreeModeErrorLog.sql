-- The error log of a FREE-MODE app (Asdamir Tools): what went wrong, readable on the app's own Error Monitoring page.
-- Free mode: everything is in this app's OWN database.
--
-- Written by the Gateway only (Logging/ErrorLog.cs there): its own warnings and errors, and those the Server sends it
-- over HTTP. Read at gateway/errors by whoever holds errors.view; marking an entry resolved needs errors.manage.
-- Rows older than the setting ErrorLog:RetentionDays are deleted by the Gateway, once an hour.
--
-- An app generated before this file existed adds it to its db/migrations and runs `asdamir db apply` BEFORE the new
-- Gateway starts. Running it again changes nothing.
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.AppLog', N'U') IS NULL
    CREATE TABLE dbo.AppLog
    (
        Id            BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AppLog PRIMARY KEY,
        CreatedAtUtc  DATETIME2(3)   NOT NULL,
        Tier          NVARCHAR(20)   NOT NULL,          -- Gateway | Server
        Level         NVARCHAR(20)   NOT NULL,          -- Warning | Error | Fatal
        Message       NVARCHAR(MAX)  NOT NULL,
        Source        NVARCHAR(255)  NULL,
        ErrorKey      NVARCHAR(100)  NULL,
        ExceptionType NVARCHAR(255)  NULL,
        Trace         NVARCHAR(MAX)  NULL,
        IsResolved    BIT            NOT NULL CONSTRAINT DF_AppLog_IsResolved DEFAULT (0),
        ResolvedAtUtc DATETIME2(3)   NULL,
        ResolvedBy    NVARCHAR(256)  NULL
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AppLog_CreatedAtUtc' AND object_id = OBJECT_ID(N'dbo.AppLog'))
    CREATE INDEX IX_AppLog_CreatedAtUtc ON dbo.AppLog (CreatedAtUtc DESC, Id DESC) INCLUDE (Level, IsResolved);
GO

CREATE OR ALTER PROCEDURE dbo.AppLog_Create
    @createdAtUtc  DATETIME2(3),
    @tier          NVARCHAR(20),
    @level         NVARCHAR(20),
    @message       NVARCHAR(MAX),
    @source        NVARCHAR(255) = NULL,
    @errorKey      NVARCHAR(100) = NULL,
    @exceptionType NVARCHAR(255) = NULL,
    @trace         NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.AppLog (CreatedAtUtc, Tier, Level, Message, Source, ErrorKey, ExceptionType, Trace)
    VALUES (@createdAtUtc, @tier, @level, @message, @source, @errorKey, @exceptionType, @trace);
END
GO

-- One page of the list, newest first, and how many rows the filters leave. The message is cut for the list; the whole
-- entry is AppLog_Get's. @search is plain text: %, _ and [ in it mean themselves.
CREATE OR ALTER PROCEDURE dbo.AppLog_List
    @level      NVARCHAR(20)  = NULL,
    @unresolved BIT           = 0,
    @fromUtc    DATETIME2(3)  = NULL,
    @toUtc      DATETIME2(3)  = NULL,
    @search     NVARCHAR(200) = NULL,
    @skip       INT           = 0,
    @take       INT           = 25
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @like NVARCHAR(810) = N'%' + REPLACE(REPLACE(REPLACE(REPLACE(@search, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%';

    SELECT Id, CreatedAtUtc, Tier, Level, CAST(LEFT(Message, 500) AS NVARCHAR(500)) AS Message, Source, ErrorKey, IsResolved
      FROM dbo.AppLog
     WHERE (@level IS NULL OR Level = @level)
       AND (@unresolved = 0 OR IsResolved = 0)
       AND (@fromUtc IS NULL OR CreatedAtUtc >= @fromUtc)
       AND (@toUtc IS NULL OR CreatedAtUtc < @toUtc)
       AND (@like IS NULL OR Message LIKE @like ESCAPE N'\' OR Source LIKE @like ESCAPE N'\' OR ErrorKey LIKE @like ESCAPE N'\')
     ORDER BY CreatedAtUtc DESC, Id DESC
    OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
    OPTION (RECOMPILE);

    SELECT COUNT(*) AS Total
      FROM dbo.AppLog
     WHERE (@level IS NULL OR Level = @level)
       AND (@unresolved = 0 OR IsResolved = 0)
       AND (@fromUtc IS NULL OR CreatedAtUtc >= @fromUtc)
       AND (@toUtc IS NULL OR CreatedAtUtc < @toUtc)
       AND (@like IS NULL OR Message LIKE @like ESCAPE N'\' OR Source LIKE @like ESCAPE N'\' OR ErrorKey LIKE @like ESCAPE N'\')
    OPTION (RECOMPILE);
END
GO

CREATE OR ALTER PROCEDURE dbo.AppLog_Get
    @id BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, CreatedAtUtc, Tier, Level, Message, Source, ErrorKey, ExceptionType, Trace, IsResolved, ResolvedAtUtc, ResolvedBy
      FROM dbo.AppLog WHERE Id = @id;
END
GO

-- The entry, and with it the open ones that carry the same error key: one cause is marked once. 0 = no such entry;
-- an entry that is resolved already stays as it is and counts.
CREATE OR ALTER PROCEDURE dbo.AppLog_Resolve
    @id    BIGINT,
    @actor NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @key NVARCHAR(100), @found INT, @rows INT;
    SELECT @found = COUNT(*), @key = MAX(ErrorKey) FROM dbo.AppLog WHERE Id = @id;
    UPDATE dbo.AppLog
       SET IsResolved = 1, ResolvedAtUtc = SYSUTCDATETIME(), ResolvedBy = @actor
     WHERE IsResolved = 0 AND (Id = @id OR ErrorKey = @key);
    SET @rows = @@ROWCOUNT;
    SELECT CASE WHEN @found = 0 THEN 0 WHEN @rows = 0 THEN 1 ELSE @rows END AS Affected;
END
GO

-- Deletes up to @maxRows entries older than @days; called again while it answers @maxRows.
CREATE OR ALTER PROCEDURE dbo.AppLog_Cleanup
    @days    INT,
    @maxRows INT = 5000
AS
BEGIN
    SET NOCOUNT ON;
    DELETE TOP (@maxRows) FROM dbo.AppLog WHERE CreatedAtUtc < DATEADD(DAY, -@days, SYSUTCDATETIME());
    SELECT @@ROWCOUNT AS Affected;
END
GO

------------------------------------------------------------------------------------------------------
-- The two permissions, the Admin role's grant of them, the menu entry and the setting.
------------------------------------------------------------------------------------------------------
MERGE dbo.Permissions AS t
USING (VALUES
    (N'errors.view', N'View this app''s error log'),
    (N'errors.manage', N'Mark entries of the error log as resolved')
) AS s(Name, Descr)
ON t.Name = s.Name
WHEN NOT MATCHED THEN INSERT (Name, Description) VALUES (s.Name, s.Descr);

DECLARE @RoleId INT = (SELECT Id FROM dbo.Roles WHERE Name = N'Admin');
IF @RoleId IS NOT NULL
    INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
    SELECT @RoleId, p.Id FROM dbo.Permissions p
     WHERE p.Name IN (N'errors.view', N'errors.manage')
       AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions rp WHERE rp.RoleId = @RoleId AND rp.PermissionId = p.Id);

IF NOT EXISTS (SELECT 1 FROM dbo.Menus WHERE Url = N'/errors')
    INSERT INTO dbo.Menus (Name, Description, Icon, Url, [Order], IsActive, IsVisible, PermissionId, CreatedBy)
    SELECT N'Error Monitoring', N'What went wrong in this app', N'warning', N'/errors', 91, 1, 1, Id, N'seed' FROM dbo.Permissions WHERE Name = N'errors.view';

INSERT INTO dbo.AppConfigurations ([Key], [Value], Category, ValueType, IsSecret, IsEncrypted, [Description], CreatedBy, UpdatedBy)
SELECT s.K, s.V, N'Logging', N'0', s.Secret, s.Secret, s.D, N'seed', N'seed'
  FROM (VALUES
    (N'ErrorLog:RetentionDays', N'30', 0, N'For how many days the entries of the error log are kept; read by the Gateway (Logging/ErrorLog.cs), which deletes older ones once an hour.')
  ) AS s(K, V, Secret, D)
 WHERE NOT EXISTS (SELECT 1 FROM dbo.AppConfigurations c WHERE c.[Key] = s.K);
GO

-- The texts, through dbo.LocalizationResource_UpsertValue; one the app already has is left as it is.
DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
    (N'Menu.Errors', N'tr-TR', N'Hata İzleme'),
    (N'Menu.Errors', N'en-US', N'Error Monitoring'),
    (N'Menu.Errors', N'ru-RU', N'Мониторинг ошибок'),
    (N'Errors.Intro', N'tr-TR', N'Uygulamanın uyarı ve hata kayıtları. {0} günden eski kayıtlar silinir (Ayarlar, ErrorLog:RetentionDays).'),
    (N'Errors.Intro', N'en-US', N'The warnings and errors of this app. Entries older than {0} days are deleted (Settings, ErrorLog:RetentionDays).'),
    (N'Errors.Intro', N'ru-RU', N'Предупреждения и ошибки этого приложения. Записи старше {0} дн. удаляются (Настройки, ErrorLog:RetentionDays).'),
    (N'Errors.ColTime', N'tr-TR', N'Zaman'),
    (N'Errors.ColTime', N'en-US', N'Time'),
    (N'Errors.ColTime', N'ru-RU', N'Время'),
    (N'Errors.ColSeverity', N'tr-TR', N'Önem'),
    (N'Errors.ColSeverity', N'en-US', N'Severity'),
    (N'Errors.ColSeverity', N'ru-RU', N'Серьёзность'),
    (N'Errors.ColTier', N'tr-TR', N'Katman'),
    (N'Errors.ColTier', N'en-US', N'Tier'),
    (N'Errors.ColTier', N'ru-RU', N'Уровень приложения'),
    (N'Errors.ColSource', N'tr-TR', N'Kaynak'),
    (N'Errors.ColSource', N'en-US', N'Source'),
    (N'Errors.ColSource', N'ru-RU', N'Источник'),
    (N'Errors.ColMessage', N'tr-TR', N'Mesaj'),
    (N'Errors.ColMessage', N'en-US', N'Message'),
    (N'Errors.ColMessage', N'ru-RU', N'Сообщение'),
    (N'Errors.ColStatus', N'tr-TR', N'Durum'),
    (N'Errors.ColStatus', N'en-US', N'Status'),
    (N'Errors.ColStatus', N'ru-RU', N'Статус'),
    (N'Errors.TierServer', N'tr-TR', N'Ekranlar'),
    (N'Errors.TierServer', N'en-US', N'Pages'),
    (N'Errors.TierServer', N'ru-RU', N'Страницы'),
    (N'Errors.TierGateway', N'tr-TR', N'Sunucu'),
    (N'Errors.TierGateway', N'en-US', N'Server'),
    (N'Errors.TierGateway', N'ru-RU', N'Сервер'),
    (N'Errors.SevAll', N'tr-TR', N'Tümü'),
    (N'Errors.SevAll', N'en-US', N'All'),
    (N'Errors.SevAll', N'ru-RU', N'Все'),
    (N'Errors.SevWarning', N'tr-TR', N'Uyarı'),
    (N'Errors.SevWarning', N'en-US', N'Warning'),
    (N'Errors.SevWarning', N'ru-RU', N'Предупреждение'),
    (N'Errors.SevError', N'tr-TR', N'Hata'),
    (N'Errors.SevError', N'en-US', N'Error'),
    (N'Errors.SevError', N'ru-RU', N'Ошибка'),
    (N'Errors.SevFatal', N'tr-TR', N'Ölümcül'),
    (N'Errors.SevFatal', N'en-US', N'Fatal'),
    (N'Errors.SevFatal', N'ru-RU', N'Фатально'),
    (N'Errors.StatusOpen', N'tr-TR', N'Açık'),
    (N'Errors.StatusOpen', N'en-US', N'Open'),
    (N'Errors.StatusOpen', N'ru-RU', N'Открыто'),
    (N'Errors.StatusResolved', N'tr-TR', N'Çözüldü'),
    (N'Errors.StatusResolved', N'en-US', N'Resolved'),
    (N'Errors.StatusResolved', N'ru-RU', N'Решено'),
    (N'Errors.From', N'tr-TR', N'Başlangıç'),
    (N'Errors.From', N'en-US', N'From'),
    (N'Errors.From', N'ru-RU', N'С'),
    (N'Errors.To', N'tr-TR', N'Bitiş'),
    (N'Errors.To', N'en-US', N'To'),
    (N'Errors.To', N'ru-RU', N'По'),
    (N'Errors.OnlyUnresolved', N'tr-TR', N'Sadece çözülmemiş'),
    (N'Errors.OnlyUnresolved', N'en-US', N'Only unresolved'),
    (N'Errors.OnlyUnresolved', N'ru-RU', N'Только нерешённые'),
    (N'Errors.SearchPlaceholder', N'tr-TR', N'Mesaj veya kaynak ara…'),
    (N'Errors.SearchPlaceholder', N'en-US', N'Search message or source…'),
    (N'Errors.SearchPlaceholder', N'ru-RU', N'Поиск по сообщению или источнику…'),
    (N'Errors.Empty', N'tr-TR', N'Filtrelere uyan hata kaydı yok.'),
    (N'Errors.Empty', N'en-US', N'No error records match the filters.'),
    (N'Errors.Empty', N'ru-RU', N'Нет записей об ошибках по фильтрам.'),
    (N'Errors.DetailTitle', N'tr-TR', N'Hata Detayı'),
    (N'Errors.DetailTitle', N'en-US', N'Error Detail'),
    (N'Errors.DetailTitle', N'ru-RU', N'Сведения об ошибке'),
    (N'Errors.ErrorKey', N'tr-TR', N'Hata anahtarı'),
    (N'Errors.ErrorKey', N'en-US', N'Error key'),
    (N'Errors.ErrorKey', N'ru-RU', N'Ключ ошибки'),
    (N'Errors.ExceptionType', N'tr-TR', N'Hata türü'),
    (N'Errors.ExceptionType', N'en-US', N'Error type'),
    (N'Errors.ExceptionType', N'ru-RU', N'Тип ошибки'),
    (N'Errors.Trace', N'tr-TR', N'Ayrıntı'),
    (N'Errors.Trace', N'en-US', N'Trace'),
    (N'Errors.Trace', N'ru-RU', N'Трассировка'),
    (N'Errors.ResolvedBy', N'tr-TR', N'Çözüldü olarak işaretleyen'),
    (N'Errors.ResolvedBy', N'en-US', N'Marked as resolved by'),
    (N'Errors.ResolvedBy', N'ru-RU', N'Отметил как решённое'),
    (N'Errors.MarkResolved', N'tr-TR', N'Çözüldü olarak işaretle'),
    (N'Errors.MarkResolved', N'en-US', N'Mark as resolved'),
    (N'Errors.MarkResolved', N'ru-RU', N'Отметить как решённое'),
    (N'Errors.ConfirmResolveBody', N'tr-TR', N'Bu kayıt ve aynı hata anahtarını taşıyan açık kayıtlar çözüldü olarak işaretlensin mi?'),
    (N'Errors.ConfirmResolveBody', N'en-US', N'Mark this entry, and the open entries with the same error key, as resolved?'),
    (N'Errors.ConfirmResolveBody', N'ru-RU', N'Отметить эту запись и открытые записи с тем же ключом ошибки как решённые?'),
    (N'Errors.ResolveSuccess', N'tr-TR', N'{0} kayıt çözüldü olarak işaretlendi.'),
    (N'Errors.ResolveSuccess', N'en-US', N'{0} entries marked as resolved.'),
    (N'Errors.ResolveSuccess', N'ru-RU', N'Отмечено как решённые: {0}.'),
    (N'Settings.Desc.ErrorLog:RetentionDays', N'tr-TR', N'Hata İzleme sayfasındaki kayıtlar kaç gün saklanır; eskileri silinir.'),
    (N'Settings.Desc.ErrorLog:RetentionDays', N'en-US', N'For how many days the entries of the Error Monitoring page are kept; older ones are deleted.'),
    (N'Settings.Desc.ErrorLog:RetentionDays', N'ru-RU', N'Сколько дней хранятся записи страницы «Мониторинг ошибок»; более старые удаляются.'),
    (N'error.errors.not_found', N'tr-TR', N'Kayıt bulunamadı. Silinmiş olabilir; sayfayı yenileyin.'),
    (N'error.errors.not_found', N'en-US', N'The entry was not found. It may have been deleted; refresh the page.'),
    (N'error.errors.not_found', N'ru-RU', N'Запись не найдена. Возможно, она удалена; обновите страницу.');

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
