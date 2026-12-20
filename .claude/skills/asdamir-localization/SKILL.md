---
name: asdamir-localization
description: Use when adding or changing any user-facing UI string / label / message in Asdamir (AdminConsole or a generated app). Localization is DB-backed — there are NO .resx files; a key must be seeded for all three cultures. Trigger on "add a label", "translate", "localize", "new UI text", hardcoded-string review.
---

# Asdamir localization (DB-backed, no .resx)

UI strings live in the **`LocalizationResource`** table (one row per `Key` × `Culture`, AppId-scoped),
seeded via SQL migrations and resolved through a DB-backed `IStringLocalizer` (`ApiStringLocalizer`) —
**never** `.resx`. The UI fetches all keys for the current culture from the API
(`GET /api/admin/localization/ui?culture=…` → `Localization_GetAllByCulture`), with an in-memory mirror
for `Persistence:UseInMemory=true` (dev/test). Deep reference: `docs/fundamentals/localization.md` and
`CLAUDE.md` → "Localization is DB-backed".

**Cultures (all three, always):** `tr-TR` (default) · `en-US` · `ru-RU`.

## To add / change a key

1. **Pick a dot-namespaced key** — e.g. `Apps.Subtitle`, `App.Dash.Welcome`. Reuse an existing namespace.

2. **Seed it in a migration** (AsdamirVault). Add a new file
   `AppManagement/db/migrations/MSSQL/AsdamirVault_0XX__<slug>.sql` (next number — see the
   `asdamir-migration` skill) with the key in **all three cultures**. There is exactly **one approved form**
   (the `audit seeds` gate fails any other): a `@Seed` table fed through the upsert procedure.
   ```sql
   DECLARE @SelfApp UNIQUEIDENTIFIER = '2826118B-646E-4824-833B-6DF8F903DED7';
   DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
   INSERT INTO @Seed ([Key], [Culture], [Value]) VALUES
       (N'Apps.Subtitle', N'tr-TR', N'<TR metni>'),
       (N'Apps.Subtitle', N'en-US', N'<EN text>'),
       (N'Apps.Subtitle', N'ru-RU', N'<RU текст>');
   DECLARE @Key NVARCHAR(200), @Culture NVARCHAR(20), @Value NVARCHAR(MAX);
   DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT [Key], [Culture], [Value] FROM @Seed;
   OPEN c; FETCH NEXT FROM c INTO @Key, @Culture, @Value;
   WHILE @@FETCH_STATUS = 0
   BEGIN
       EXEC dbo.LocalizationResource_UpsertValue
           @appId = @SelfApp, @key = @Key, @category = N'AdminConsole.UI', @culture = @Culture, @value = @Value;
       FETCH NEXT FROM c INTO @Key, @Culture, @Value;
   END
   CLOSE c; DEALLOCATE c;
   ```
   **Scope (`@appId`) decides who reads it:** the self-app id above → the admin console; a managed app's id →
   that app only; `NULL` → **global, inherited by every managed app and not read by the console** — used for
   one thing only, the text of the framework's own components. Never write a raw `INSERT`/`MERGE` at the table.

   **Text of a package component** (`BarcodeScanner.*`, `Ocr.*`, `IntPhone.*`, `Country.*` — resolved through
   `IComponentLocalizer`, not `L["…"]`) has an English fallback in code, so a missing seed shows no symptom.
   A new component key is seeded in **three** places: the console (`@appId = @SelfApp`), globally
   (`@appId = NULL`), and the free-mode template `FreeModeManagementSeed.sbn`.

3. **Add the same key to the in-memory seed mirror** so `UseInMemory` (dev/test, and the AdminConsole's
   default mode) sees it — `AppManagement/src/Asdamir.AdminConsole.Api/Localization/UiLocalization.cs`
   (`UiLocalizationSeed`), all three cultures. **If you skip this, in-memory runs show the raw key.**

4. **Use it** in the component:
   ```razor
   @inject Asdamir.Web.Localization.ApiStringLocalizer L
   <span>@L["Apps.Subtitle"]</span>
   ```

5. **Apply the migration** with the journaled runner (`asdamir-migration` → `asdamir db apply`).

6. **Interactive Server pages:** culture is re-applied per circuit by `CultureCircuitHandler`
   (`UseRequestLocalization` only covers SSR) — already wired; don't re-implement.

### Generated apps
A generated app's UI strings live centrally in AsdamirVault scoped to its `AppId`, seeded via its
`db/admin-onboarding/register_<app>.sql` (run against AsdamirVault), not the app's own DB. Add new keys
there (+ the scaffold's localization seed) for all three cultures.

## DON'T
- **Don't create or reintroduce `.resx`** files anywhere.
- **Don't seed only one culture** — always tr-TR + en-US + ru-RU, or the others fall back to the key.
- **Don't forget the in-memory mirror** (step 3) — the migration alone won't show in `UseInMemory` mode.
- **Don't hardcode the literal** in markup/`Program.cs` — every user-facing string is a key.

## Oracle
A text is seeded on both databases. For AsdamirVault write the Oracle migration's rows through
`LocalizationResource_UpsertValue(p_appId => …)` inside a `BEGIN … END;` block, a non-ASCII text as
`UNISTR('…')`, and regenerate the seed extract. In a free-mode app add the row to the SQL Server seed only —
the Oracle seed is derived from it when the app is generated.
