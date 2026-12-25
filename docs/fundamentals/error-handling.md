# Error Handling

**Package:** `Asdamir.Core` · **Namespace:** `Asdamir.Core.ErrorHandling`

## Introduction

Asdamir favours **explicit, structured errors** over unhandled exceptions:

- A functional `Result` type for expected failures.
- A global exception middleware that converts anything uncaught into an **RFC-7807 ProblemDetails** response.
- Multi-language **error translation** so clients receive a localized, safe message.
- A **dead-letter queue (DLQ)** for failures that must not be lost.

## Registration

```csharp
builder.Services.AddGlobalExceptionHandling();
...
app.UseGlobalExceptionHandling();   // place early so it wraps the whole pipeline
```

This is also included in the `AddFramework()` / `UseFramework()` umbrella.

## ProblemDetails mapping

Uncaught exceptions are mapped to a ProblemDetails body by `IProblemDetailsMapper`. The default mapper:

- maps `DomainException` (and known infrastructure exceptions) to the right status code,
- sets a stable `type` URN and an `Extensions["code"]` error code,
- localizes the `Title` via the error-translation service,
- **never leaks** raw exception messages, stack traces or backend/library versions.

If the response has **already started** when the exception surfaces (a streamed body, flushed headers), no error document can be written any more: the middleware still logs the exception in full and then **rethrows**, so the server aborts the connection rather than appending JSON to a half-sent body.

```csharp
throw new DomainException("orders.not_found", "Order was not found.");
// → 404 ProblemDetails { type, title (localized), extensions.code = "orders.not_found" }
```

### Database failures: `database.error` and `database.connection.error`

An unhandled database exception (any `DbException`, also wrapped in another exception) gets one of two error
keys:

| Key | When |
| --- | --- |
| `database.connection.error` | The driver's error number says the database could not be **reached or signed in to**: server or listener not found, connection refused or cut, database cannot be opened, sign-in refused, account locked. |
| `database.error` | Every other database failure: a missing procedure or table, a constraint, a conversion, a deadlock, a timeout (a slow query and a slow connect carry the same number), and any driver other than SQL Server's and Oracle's. |

Before Core 2.14.0 every database failure was `database.connection.error`, so an error list said "connection"
for a stored procedure that did not exist. The number is read from the driver's exception (`SqlException`,
`OracleException`); a number that is not on the connection list is a general failure — being vague is
harmless, saying "connection" wrongly sends the search to the network.

**Upgrading.** Add a text for `error.database.error` (category `ERROR`, your three cultures) wherever you
seeded `error.database.connection.error`; without one the caller sees the generic sentence. Anything that
filters or alerts on the key `database.connection.error` now sees only real connection failures. Rows already
in a log keep the key they were written with.

### Where the sentence comes from

The title of an error answer is the text of `error.<key>` in the caller's language, then of
`error.error.generic`, then one built-in English sentence. The handling reads texts through
`ILocalizationService` — **with none registered, every error is the built-in sentence**. The keys it can
name by itself: `error.generic`, `error.internal.server`, `error.bad.request`, `error.not.found`,
`auth.unauthorized`, `auth.forbidden`, `validation.required`, `file.not.found`, `network.timeout`,
`network.error`, `database.error`, `database.connection.error` (plus the code of any `DomainException` you throw).

| App | Reads texts through | The twelve texts come from |
| --- | --- | --- |
| Generated, commercial (Tools 2.53.0+) | `Http/CentralErrorTexts.cs` — from the control plane, once per language, kept five minutes | the control plane, seeded once for every app |
| Generated, free mode | `Auth/FreeLocalizationService.cs` — the app's own table | the app's own seed |
| Your own host | whatever `ILocalizationService` you register | your seed |

### A refusal a controller returns: `AddProblemDetailsTexts()`

An unhandled exception is not the only error answer. A controller that returns `NotFound()`, `Conflict()`,
`BadRequest()` or `ValidationProblem(ModelState)` — and the validation answer ASP.NET Core writes by itself
before the action runs — never reaches the exception handling, and ASP.NET Core titles such an answer in
English whatever the caller speaks: "Not Found", "One or more validation errors occurred.". A page that shows
the answer's title (`ToUserMessageAsync`) then shows that sentence on a Turkish or Russian page.

```csharp
builder.Services.AddGlobalExceptionHandling();
builder.Services.AddProblemDetailsTexts();   // words the refusals controllers return
```

`AddProblemDetailsTexts()` adds `ProblemDetailsTextFilter` to every MVC controller. It replaces the title
with the text of `error.<key>` — same language rule, same texts, same fallback to `error.error.generic` as
above — and adds `errorKey` and `userLanguage` to the answer. Status, `detail` and the per-field `errors` of a
validation answer are left as they are.

| Answer | Key | Text key |
| --- | --- | --- |
| a validation answer (also a 422) | `validation.failed` | `error.validation.failed` |
| 400 | `error.bad.request` | `error.error.bad.request` |
| 401 | `auth.unauthorized` | `error.auth.unauthorized` |
| 403 | `auth.forbidden` | `error.auth.forbidden` |
| 404 | `error.not.found` | `error.error.not.found` |
| 409 | `error.conflict` | `error.error.conflict` |
| 5xx | `error.internal.server` | `error.error.internal.server` |
| any other refusal | `error.generic` | `error.error.generic` |

What it does **not** touch: an answer that already carries an `errorKey`; a title you wrote yourself
(`Problem(title: "…")`) — only a title the framework wrote is replaced; an answer that is not a problem
document (`Conflict(new { error = "…" })`); anything a minimal-API endpoint writes (the filter reads MVC
results). With no `ILocalizationService` registered, or when neither the key's text nor the generic one is
found, the answer stays as the framework wrote it. To say something more specific than "Resource not found",
throw a `DomainException` with your own code, or return a problem that carries your own `errorKey` and title.

A generated Gateway registers it (both modes); the two texts beyond the exception handling's twelve —
`error.validation.failed` and `error.error.conflict` — are seeded for every managed app in the control plane
(`AsdamirVault_264`) and in a free-mode app's own seed.

### A request the caller abandoned

When the caller goes away mid-request — a closed tab, a navigation, a client process that stopped — the work
waiting on the request's cancellation token ends in an `OperationCanceledException`. That is **not an error**:
nothing failed and nobody is left to answer. The middleware logs it at *Information* ("Request abandoned by
the caller"), records status **499** for request logs and metrics, and writes no error document. (Before
Core 2.3.1 it was logged as an unhandled 500 with the key `network.timeout`, and so reached the central error
list — one row for every app restart that caught a request in flight.)

Only the **caller's** cancellation is treated this way. A cancellation from anywhere else — an outbound call
that timed out while the caller is still waiting — is still handled as the error it is.

## The `Result` type

Use `Result` / `Result<T>` for expected, non-exceptional failures:

```csharp
public async Task<Result<Order>> GetAsync(Guid id)
{
    var order = await _repo.FindAsync(id);
    return order is null
        ? Result<Order>.Fail("orders.not_found")
        : Result<Order>.Ok(order);
}
```

## Error translation

`IErrorTranslationService` resolves an error key + language to a localized message, with fallbacks (requested culture → English → generic). Translations are sourced from the database, so operations can edit them without a redeploy.

## Dead-letter queue

Failures that cannot be retried inline are written through `IDlqWriter` (a file-backed writer ships by default) so they can be inspected and replayed rather than silently dropped.

## Correlation

Every request carries a correlation ID (see [Observability](observability.md)); it flows into logs, ProblemDetails and outbound HTTP calls so a single failure can be traced end-to-end.

An inbound `X-Correlation-Id` header is reused only when it looks like an id: **at most 64 characters** of ASCII letters, digits, `.`, `_` or `-`. Anything else — an oversized value, control characters, a comma-joined multi-value header — is discarded and a new id is generated, because the value is echoed into the response header and every log line. A rejected value is replaced, not sanitised: a "cleaned" id would correlate with nothing upstream.

## See also

- [Validation](validation.md) · [Observability](observability.md) · [Localization](localization.md)
