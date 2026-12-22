# Asdamir Documentation

<div class="asd-hero" markdown>

Build secure .NET 10 + Blazor applications in minutes — and keep them under control.

A CLI that generates working applications, a control plane that manages them from one place, and a tamper-evident ledger of what AI agents did. On SQL Server or Oracle, on your own servers.

[Get started](getting-started.md){.md-button .md-button--primary} [CLI reference](cli.md){.md-button} [Follow the demo](demo/customer-order-management.md){.md-button}

</div>

```bash
dotnet tool install -g Asdamir.Tools
asdamir new app DemoApp --mode free
cd DemoApp
asdamir new feature Product --fields "Name:string,Price:decimal"
./restart-demoapp.sh
```

<div class="grid cards" markdown>

-   **[Getting Started](getting-started.md)**

    Install the packages, wire up the framework and run your first app.

-   **[Fundamentals](#fundamentals)**

    Authentication, authorization, multi-tenancy, data access, localization — one page per building block.

-   **[CLI (`asdamir`)](cli.md)**

    Generate apps, entities and pages; apply migrations; audit the code; manage secrets.

-   **[UI Components](ui-components.md)**

    Grid, inputs, dialogs, charts and export, with one shared theme.

-   **[Agent Audit](fundamentals/agent-audit.md)**

    A hash-chained, signed record of what AI agents did, verifiable by a third party.

-   **[Demo](demo/customer-order-management.md)**

    A complete customer and order app, built step by step with the CLI.

</div>

Welcome to the Asdamir documentation. Asdamir is a security-first application framework for **.NET 10 + Blazor**, delivered as six NuGet packages (`Asdamir.Core`, `Asdamir.Data`, `Asdamir.Data.Oracle`, `Asdamir.Web`, `Asdamir.Payments`, `Asdamir.Tools`) plus `AppManagement`, the control plane that registers, configures and manages the apps built on it. It runs on SQL Server or Oracle Database 23ai and later.

> New here? Start with **[Getting Started](getting-started.md)**, then skim the **Fundamentals** for the building blocks you need.

## Getting started

| Page | What you'll learn |
|---|---|
| [Getting Started](getting-started.md) | Install the packages, wire up `AddFramework()` / `UseFramework()`, and run your first app |
| [Architecture](ARCHITECTURE.md) | Platform topology, repository roles, two-tier RBAC, cross-app orchestration |
| [Demo: customer order management](demo/customer-order-management.md) | A complete app built step by step with the CLI |

## Fundamentals

The framework is organized as composable building blocks. Each can be enabled independently via its `Add…` extension on `IServiceCollection`.

| Page | Package | Summary |
|---|---|---|
| [Modules](fundamentals/modules.md) | `Asdamir.Core` | Package features as self-registering `IModule`s with a managed lifecycle |
| [Authentication](fundamentals/authentication.md) | `Asdamir.Core` / `Asdamir.Web` | JWT issuance/validation, refresh-token rotation, two-factor (2FA) |
| [Authorization](fundamentals/authorization.md) | `Asdamir.Core` / `Asdamir.Web` | Permissions, policies, route authorization, two-tier RBAC |
| [Multi-Tenancy](fundamentals/multi-tenancy.md) | `Asdamir.Core` | Tenant resolution (claims/header) and the ambient `ITenantContext` |
| [Validation](fundamentals/validation.md) | `Asdamir.Core` | FluentValidation, custom attributes, and the business-rule engine |
| [Error Handling](fundamentals/error-handling.md) | `Asdamir.Core` | `Result`, RFC-7807 ProblemDetails, error translation, dead-letter queue |
| [Data Access](fundamentals/data-access.md) | `Asdamir.Data` / `Asdamir.Data.Oracle` | Dapper repositories over one connection abstraction — SQL Server or Oracle 23ai+ |
| [Configuration & Feature Flags](fundamentals/configuration.md) | `Asdamir.Data` | Database-backed dynamic configuration and feature toggles |
| [Background Jobs](fundamentals/background-jobs.md) | `Asdamir.Data` | Hangfire-based scheduling, execution and dashboard |
| [Background Runs](fundamentals/background-runs.md) | `Asdamir.Core` / `Asdamir.Data` | Trigger → run in background → query status/progress for long-running ops (self-hosted runner, restart-recovery, throttled progress) |
| [Transactional Outbox](fundamentals/outbox.md) | `Asdamir.Data` | Reliable mail/SMS delivery with retry, backoff and dead-lettering |
| [Localization](fundamentals/localization.md) | `Asdamir.Web` | API-backed, multi-culture string localization with caching |
| [Audit Logging](fundamentals/audit-logging.md) | `Asdamir.Core` / `Asdamir.Web` | Capture security-relevant actions to an audit trail |
| [Agent Audit](fundamentals/agent-audit.md) | `Asdamir.Core` / `Asdamir.Data` | A tamper-evident ledger of what AI agents do: hash chain, signatures, four-eyes fold, offline archive verification — specifications: [Canonicalization v1](fundamentals/agent-audit-canonicalization-v1.md) · [v2](fundamentals/agent-audit-canonicalization-v2.md), [Archive Format v1](fundamentals/agent-audit-archive-format-v1.md) · [v2](fundamentals/agent-audit-archive-format-v2.md) |
| [Encryption](fundamentals/encryption.md) | `Asdamir.Core` | AES-GCM encryption + PBKDF2 key derivation for data at rest |
| [Billing](fundamentals/billing.md) | `Asdamir.Payments` | Subscriptions and one-off payments through Paddle (Merchant-of-Record), in commercial and free mode |
| [Observability](fundamentals/observability.md) | `Asdamir.Core` / API tiers | Serilog logs, correlation IDs, **OpenTelemetry** traces+metrics (incl. SQL/Dapper), health probes |

## Web & UI

| Page | Summary |
|---|---|
| [Web Security](web-security.md) | CSP nonce, security headers, rate limiting, Data Protection, auto-logout |
| [UI Components](ui-components.md) | The FluentUI Blazor component library (DataGrid, dialogs, charts, export…) |

## Tooling & operations

| Page | Summary |
|---|---|
| [CLI (`asdamir`)](cli.md) | Scaffolding, `audit lint`, `db apply` (journaled migrations), `secrets` |
| [Web Security](web-security.md) | CSP, headers, rate limiting (scale-out), Data Protection keys |
| [Secret Management & Rotation](secret-rotation.md) | Secret inventory + EncryptionKey / Jwt:Key / client-secret rotation |
| [Mobile App (MAUI)](mobile.md) | MAUI Blazor Hybrid scaffold — login, nav drawer, offline cache |

## Conventions used in these docs

- Code samples target **.NET 10** and assume a top-level `Program.cs`.
- `IServiceCollection` extensions are named `Add…`; pipeline (`IApplicationBuilder`) extensions are named `Use…`.
- Secrets are never read from `appsettings.json` — see [Getting Started → Configuration](getting-started.md#configuration-secrets).
