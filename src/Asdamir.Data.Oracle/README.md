# Asdamir.Data.Oracle

Oracle Database (23ai and later) behind [Asdamir](https://www.nuget.org/packages/Asdamir.Core)'s
`IDbConnectionFactory`. A separate package, so an app on SQL Server does not carry the Oracle driver.

> **1.0.** The Asdamir control plane and the apps `asdamir new app --db oracle` generates — commercial and
> free mode — run on this package. Oracle Database **23ai and later**.

```bash
dotnet add package Asdamir.Data.Oracle
```

```csharp
builder.Services.AddOracleDataAccess(builder.Configuration);   // ConnectionStrings:Default
// "User Id=…;Password=…;Data Source=//host:1521/service"
```

## What it does

Repositories written for SQL Server keep their calls. The connection this factory hands out carries them out
the Oracle way:

```csharp
using var conn = await factory.CreateAsync(ct);
var users = await conn.QueryAsync<User>("dbo.User_List", new { appId }, commandType: CommandType.StoredProcedure);
```

- **Procedure name:** `dbo.User_List` is called as `User_List`.
- **Parameters:** `appId` (or `@appId`) is bound to the procedure's `p_appId`. A parameter the procedure does
  not declare is refused with an `ArgumentException` naming it — never dropped.
- **Result sets:** each result set of the SQL Server procedure is one `OUT SYS_REFCURSOR` parameter of the
  Oracle procedure, in the same order. The connection reads the procedure's signature from the data dictionary
  and binds them; `QueryAsync`, `QueryMultipleAsync` and `ExecuteScalarAsync` read as they always did.
- **Types:** a `Guid` is `RAW(16)`, big-endian (`OracleGuid` — `RAWTOHEX(col)` is the Guid without dashes); a
  `bool` is `NUMBER(1)`; a number is read as the .NET type its declared width stands for (`NUMBER(10)` → `int`,
  `NUMBER(19)` → `long`, `NUMBER(p, s)` → `decimal`).
- **Text compares without regard to case**, as on SQL Server: every connection sets `NLS_COMP = LINGUISTIC`,
  `NLS_SORT = BINARY_CI`. Index a text column as `NLSSORT(col, 'NLS_SORT=BINARY_CI')`.
- A statement sent as text is passed through as written (Oracle SQL, `:name` binds).

## Writing the Oracle procedure

```sql
CREATE OR REPLACE PROCEDURE User_List (
  p_appId  IN RAW,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR SELECT Id, Email, Name FROM Users WHERE AppId = p_appId ORDER BY Id;
END;
/
```

A procedure whose SQL Server form ends with `SELECT @@ROWCOUNT` opens a cursor over the saved `SQL%ROWCOUNT`.
A refusal is `RAISE_APPLICATION_ERROR(-20xxx, '…')`. Apply scripts with `asdamir db apply --provider oracle`.

### Rules that bite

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

## Differences worth knowing

- An empty `NVARCHAR2` is `NULL`.
- Three text comparisons differ from SQL Server's default collation: Oracle treats dotted `İ` as `i`, does not
  treat `ß` as `ss`, and does not ignore a trailing space.
- `BeginTransaction()` means ReadCommitted; Snapshot isolation does not exist.
