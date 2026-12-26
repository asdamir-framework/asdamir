---
name: asdamir-migration
description: Use when writing or applying a SQL schema/seed migration for AsdamirVault (the control-plane DB) or a generated app's own database. Covers the journaled `db apply` runner, idempotency rules, GO batching, and the strict central-vs-business table placement. Trigger on "add a migration", "change the schema", "new table/proc/column", "seed data", "apply migrations".
---

# Asdamir migrations

Migrations are plain `*.sql` applied **in filename order, exactly once each**, by the journaled runner
`asdamir db apply` (records applied files in `dbo.__SchemaMigrations`; re-runs skip what's done). Deep
**Two databases, equal: SQL Server and Oracle (23ai+). PostgreSQL is not supported.** Oracle scripts are
applied with `asdamir db apply --provider oracle --migrations <dir>` — journal table `SchemaMigrations`; a
statement ends with `;`, a PL/SQL unit with a line holding only `/`; a procedure that does not compile fails
its script. See the **Oracle** section below and `docs/cli.md` → `db apply` → Oracle. Deep
reference: `AppManagement/db/README.md`, `docs/cli.md` → `db apply`, memory `2026-06-14-journaled-migration-runner`.

## Where a migration goes (the placement RULE — highest priority)

- **AsdamirVault** (`AppManagement/db/migrations/`) owns ALL the **management/central** tables, with an
  **`AppId` column** separating each app's rows: `Users`, `Roles`, `Permissions`, `RolePermissions`,
  `UserRoles`, `Menus`, `UserMenuPermissions`, `AppConfigurations`, `LocalizationResource`, `AppLog`, …
- **A generated app's own DB** (`<App>/db/migrations/`, e.g. `GeneratedAppDb`) holds **ONLY its business
  data** (starts with `DemoItems`; grows via `asdamir new entity`).
- **NEVER** put `Users`/`Roles`/`Permissions`/`Menus`/`AppConfigurations`/… or their seed into a generated
  app's `DbSchema.sql` / `DbSeed.sql`. The app reaches that central data through AppManagement's API.
  (See `CLAUDE.md` → the CENTRAL RULE.)

## Writing the file

1. **Name (two conventions — both apply in filename order):**
   - **AsdamirVault control plane** (`AppManagement/db/migrations/`): `AsdamirVault_0XX__<slug>.sql` — `XX` =
     the next number after the highest existing (`ls AppManagement/db/migrations/ | sort | tail -1`).
   - **A generated app's OWN DB** (`<App>/db/migrations/`): a **timestamped Flyway-style** name
     `V<yyyyMMddHHmmss>__<phase>.sql` — e.g. `V20260613065354__schema.sql`, `…__bootstrap.sql`,
     `…__seed.sql` (the CLI's `Migration.sbn` emits `V{{ MigrationStamp }}__<slug>`). The timestamp
     guarantees ordering for app-side migrations added over time.
2. **Be idempotent** (guards everywhere — the runner skips applied files, but idempotency keeps a
   re-apply / partial-failure safe):
   - Tables/indexes/constraints: `IF OBJECT_ID(N'[dbo].[X]', N'U') IS NULL CREATE TABLE …` / `IF NOT EXISTS (…)`.
   - Procedures: `CREATE OR ALTER PROCEDURE …`.
   - Seed rows: `MERGE … WHEN NOT MATCHED THEN INSERT` or `IF NOT EXISTS … INSERT`.
3. **`GO` batches:** the runner splits on lines that are exactly `GO` (SqlClient doesn't understand `GO`).
   `CREATE OR ALTER PROCEDURE` must be the first statement in its batch → put a `GO` before it.
4. **No outer transaction is imposed** by the runner (some migrations self-manage `BEGIN TRAN`; some carry
   DDL that can't run in a transaction). If a migration needs atomicity, wrap it itself.

## Applying + verifying (cross-platform)
```bash
asdamir db apply --server <sql> --database AsdamirVault --user <login> --password <pwd> \
  --migrations AppManagement/db/migrations/MSSQL
#   add --create-database for a fresh catalog; on Windows you may drop --user for integrated auth.
# For a GENERATED APP's migrations (db/migrations under its Gateway), omit the connection entirely —
#   `asdamir db apply --migrations db/migrations` resolves ConnectionStrings:Default from the Gateway
#   user-secret (then the ConnectionStrings__Default env var), so no SQL password touches the CLI.
# One script of a folder (a registered app's db/admin-onboarding, whose registration script must not run again):
#   asdamir db apply --migrations db/admin-onboarding --file seed_app_texts.sql
```
Before pushing, prove it on a throwaway DB: apply (N applied) → re-run (`Done. 0 new … N skipped`).

## DON'T
- **Don't add management tables/seed to a generated app's DB** — central data lives in AsdamirVault, AppId-scoped.
- **Don't edit an already-applied migration** — the runner detects the changed content, warns, and will
  NOT re-run it (so your edit silently won't take). **Add a new migration instead.** And when a GATE goes red
  on one, **don't silence it either**: `audit-lint:ignore` is not an option: either the scanner misreads the
  file → **fix the scanner**, or the form really is forbidden and unfixable → **add a reviewed, commented entry
  to `packaging/seed-form-allowlist.txt`**. (Full rule: CLAUDE.md → "AN APPLIED (or PUSHED) MIGRATION IS
  IMMUTABLE".)
- **Don't invent a localization-seed spelling** — AUD018 (`asdamir audit seeds`) allows exactly one: a
  `@Seed TABLE ([Key],[Culture],[Value])` of `(N'Key', N'<culture>', N'Value')` tuples looped through
  `dbo.LocalizationResource_UpsertValue`. An ad-hoc `INSERT`/`MERGE` at `dbo.LocalizationResource` skips the
  proc's SelfApp→`AppId NULL` mapping (the row lands in a scope the console never reads); one `EXEC` per row
  with a literal key makes the seed unreadable as a set. `AsdamirVault_128` is the model.
- **Don't grant permissions by pattern** — AUD017: `p.Name LIKE N'%.read'` in a statement writing
  `dbo.Permissions`/`dbo.RolePermissions` fails the build. Name the codes: `p.Name IN (N'…', N'…')`.
- **Don't rely on a re-apply** of a non-idempotent script — write idempotent guards; the journal is the
  safety net, not an excuse.

## Oracle — every database change is made for both (RULE)

- **AsdamirVault:** a migration is TWO files under one number —
  `AppManagement/db/migrations/MSSQL/AsdamirVault_NNN__x.sql` and `…/Oracle/AsdamirVault_NNN__x.sql` — tables,
  procedures, triggers AND seed rows. Gates: `BothDatabasesGateTests` (a number on one side only fails; a real
  one-sided fix is listed with its reason in `packaging/oracle/one-database-only.txt`), the seed extract
  (`vault-seed.json`) and the object catalog (`vault-catalog.txt` + `catalog-differences.txt`) — regenerate
  both after a change (`ASDAMIR_WRITE_VAULT_SEED=1` / `ASDAMIR_WRITE_VAULT_CATALOG=1` on their SQL Server tests).
  The Oracle baseline (`AsdamirVault_000_baseline_*`) is frozen: a correction is a new numbered migration.
- **A generated app:** the product is recorded in `.asdamir/template.json` (`"database"`); `new entity`,
  `new feature`, `new page`, `add field` and `rollback` write and run the Oracle forms by themselves. A
  hand-written migration in an Oracle app is PL/SQL.
- **Scaffold templates:** a template that writes SQL has an Oracle twin (`…Oracle.sql` / `…Oracle.sbn`); change
  both in the same edit. A free-mode seed's ROWS are written once, in the SQL Server seed — the Oracle seed is
  derived from them (`OracleSeed`).

### Writing the Oracle file

- **A procedure is written to fit the call the repository already makes:** the same name without `dbo.`, one
  `p_<name>` argument per parameter, and one `OUT SYS_REFCURSOR` per result set of the SQL Server procedure,
  in the same order. "Rows affected" is a cursor over the saved `SQL%ROWCOUNT`. It never commits.
- **A time parameter is `TIMESTAMP_UNCONSTRAINED`, not `TIMESTAMP`** — a parameter declared `TIMESTAMP` rounds
  what it is given to microseconds; a .NET time has seven digits. (A column says its precision: `TIMESTAMP(7)`.)
- **An empty text is `NULL`.** A required text column refuses `''`; a large-text column that must not be NULL
  holds `EMPTY_CLOB()`. A large-text column cannot be compared with `=` — compare its first characters
  (`DBMS_LOB.SUBSTR`).
- **Text compares without regard to case** (the connection says so on open), so a key that contains text is
  a unique index over `NLSSORT(col, 'NLS_SORT=BINARY_CI')`. Where a comparison must be exact (a token, a
  digest), write `NLSSORT(a, 'NLS_SORT=BINARY') = NLSSORT(b, 'NLS_SORT=BINARY')` in a `WHERE` or an `IF`, and
  `RAWTOHEX(NLSSORT(a, 'NLS_SORT=BINARY')) = RAWTOHEX(NLSSORT(b, 'NLS_SORT=BINARY'))` anywhere else — inside a
  `CASE` the first form can be evaluated by the session's rule again. Test it with the other-case value.
- **`ORDER BY` on a column that can be NULL says where the NULLs go** (`x DESC NULLS LAST`): SQL Server sorts
  NULL lowest, Oracle highest.
- **Only a word Oracle reserves is quoted** (`"Order"`, `"Number"`, `"Size"`); a quoted name is case-sensitive
  for ever. `Key` and `Value` are not reserved.
- **Oracle answers "created" for a procedure that does not compile.** `asdamir db apply --provider oracle`
  reads the compile errors after each script and fails it; a script run any other way must do the same.
- Idempotent by `CREATE TABLE IF NOT EXISTS`, `CREATE INDEX IF NOT EXISTS`, `CREATE OR REPLACE`, `MERGE`; a
  refusal is `RAISE_APPLICATION_ERROR(-20xxx, …)` (T-SQL `THROW 50xxx` keeps its last three digits).
- A seed text with a non-ASCII character or a line break is `UNISTR('…')`.
- Prove it by running it: the store's contract tests against a real Oracle (`Oracle…IntegrationTests`), and
  mutate the PL/SQL through `packaging/mutate.py`. A procedure that compiles is not a procedure that works.
