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

## Oracle (`Asdamir.Data.Oracle`, 0.9)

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
space. Before 1.0 the package's API may change; the generated-app templates do not use it yet.

## Conventions

- **Stored procedures over inline SQL** where practical — the management app routes every operation through canonical `dbo.*` procs.
- Wrap connections (and Dapper `using var` readers) in `using` so they're disposed deterministically.
- Pass `CancellationToken` through `CommandDefinition`.

## Custom type handlers

Register Dapper type handlers (e.g. JSON columns ⇄ `string[]`) once at startup. The management app ships a `JsonStringArrayHandler` as a reference.

## Migrations

Schema is managed with ordered SQL migration scripts. The CLI can scaffold a new migration:

```bash
dotnet run --project src/Asdamir.Tools -- entity new Order   # generates entity + repository + migration
```

## See also

- [Configuration & Feature Flags](configuration.md) · [Background Jobs](background-jobs.md) · [CLI](../cli.md)
