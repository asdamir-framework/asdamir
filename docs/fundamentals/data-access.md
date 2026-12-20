# Data Access

**Package:** `Asdamir.Data` · **Namespace:** `Asdamir.Data`, `Asdamir.Core.Contracts`

## Introduction

Asdamir uses **Dapper** for data access — fast, explicit SQL with no change-tracking surprises — over a connection abstraction, so the same repository code runs against **SQL Server** and — with the `Asdamir.Data.Oracle` package — **Oracle Database** (23ai and later).

## Connection abstraction

`IDbConnectionFactory` (`Asdamir.Core.Contracts`) hands out open `IDbConnection`s; `IDbProvider` describes the active database engine (`DbProviderType`). Repositories depend on the factory, not on a concrete provider:

```csharp
public sealed class OrderRepository(IDbConnectionFactory factory)
{
    public async Task<Order?> GetAsync(Guid id)
    {
        using var conn = factory.Create();
        return await conn.QuerySingleOrDefaultAsync<Order>(
            "dbo.Order_Get", new { id }, commandType: CommandType.StoredProcedure);
    }
}
```

> The management app uses an async factory variant (`CreateAsync(ct)`) for its stores; pick the shape that matches your hosting.

## Oracle (`Asdamir.Data.Oracle`)

A separate package, so an app on SQL Server does not carry the Oracle driver:

```csharp
builder.Services.AddOracleDataAccess(builder.Configuration);   // ConnectionStrings:Default
```

Its connections carry out the calls a repository already makes for SQL Server: `dbo.Order_Get` is called as
`Order_Get`, a parameter `id` is bound to the procedure's `p_id`, each result set is an `OUT SYS_REFCURSOR`
of the Oracle procedure (in the same order), a `Guid` is `RAW(16)`, a `bool` is `NUMBER(1)`, and text compares
without regard to case. So the repository above runs unchanged; what is written for Oracle is the procedure:

```sql
CREATE OR REPLACE PROCEDURE Order_Get (p_id IN RAW, p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR SELECT * FROM Orders WHERE Id = p_id;
END;
/
```

A parameter the procedure does not declare is refused by name. Scripts are applied with
`asdamir db apply --provider oracle` (see the [CLI](../cli.md)). Three text comparisons differ from SQL Server's
default collation: Oracle treats dotted `İ` as `i`, does not treat `ß` as `ss`, and does not ignore a trailing
space.

Everything Asdamir is runs on it: the control plane (`Persistence:Provider=Oracle`), a commercial or free-mode
app generated with `asdamir new app --db oracle` — its tables, procedures and seeds are then written for
Oracle and the C# is the same — and the CLI's vault commands (`--vault-provider oracle`). Oracle Database 23ai
and later; PostgreSQL is not supported.

### Writing a procedure for Oracle — rules that bite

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

## Conventions

- **Stored procedures over inline SQL** where practical — the management app routes every operation through canonical `dbo.*` procs.
- Wrap connections (and Dapper `using var` readers) in `using` so they're disposed deterministically.
- Pass `CancellationToken` through `CommandDefinition`.

## Custom type handlers

Register Dapper type handlers (e.g. JSON columns ⇄ `string[]`) once at startup. The management app ships a `JsonStringArrayHandler` as a reference.

## Migrations

Schema is managed with ordered SQL migration scripts. The CLI can scaffold a new migration:

```bash
asdamir new entity Order --fields "Number:string,Total:decimal"   # entity + repository + migration (T-SQL, or PL/SQL in an app generated with --db oracle)
```

## See also

- [Configuration & Feature Flags](configuration.md) · [Background Jobs](background-jobs.md) · [CLI](../cli.md)
