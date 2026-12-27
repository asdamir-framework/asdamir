# Background Jobs

**Package:** `Asdamir.Data` · **Namespace:** `Asdamir.Data.HangfireJobs`

## Introduction

Asdamir runs background and scheduled work on **Hangfire**, with a thin framework layer that gives jobs a uniform contract, a scheduler and a DI-resolvable executor.

## Registration

```csharp
builder.Services.AddCoreHangfireJobs(options => options.AppQueue = "orders");   // scheduler + executor
builder.Services.AddJob<NightlyReconcileJob>();                                 // each job type

// Hangfire itself is the host's: its storage, and the server that runs the jobs.
builder.Services.AddHangfire(c => c.UseSqlServerStorage(connectionString).UseCoreHangfireJobs());
builder.Services.AddHangfireServer(o => o.Queues = new[] { "orders" });
```

The framework ships no monitoring page of its own. Hangfire's dashboard can be mapped by the host
(`app.UseHangfireDashboard`, package `Hangfire.AspNetCore`) — put it behind authorization. Hangfire has no storage for
Oracle here; an app on Oracle uses [Background Runs](background-runs.md) or a hosted service.

## Writing a job

Implement `IJob` and return a `JobResult` — **return failure, don't swallow it**:

```csharp
public sealed class NightlyReconcileJob : IJob
{
    public string Name => nameof(NightlyReconcileJob);

    public async Task<JobResult> ExecuteAsync(IJobContext ctx, CancellationToken ct = default)
    {
        try
        {
            await ReconcileAsync(ct);
            return JobResult.Success(TimeSpan.FromMinutes(2));
        }
        catch (Exception ex)
        {
            return JobResult.Failure(ex.Message);   // re-thrown so Hangfire retry fires
        }
    }
}
```

> A failing `JobResult` is re-thrown by the executor so Hangfire marks the job failed and applies `AutomaticRetry` — a job that "logs and returns success" hides outages.

## Scheduling

Use the scheduler abstraction to enqueue or schedule recurring jobs by type:

```csharp
public sealed class Bootstrap(IJobScheduler jobs)
{
    public Task ConfigureAsync() => jobs.RecurringAsync<NightlyReconcileJob>("0 2 * * *"); // 02:00 daily
}
```

`IJobScheduler` (`Asdamir.Data.HangfireJobs`) schedules by job **type** — `RecurringAsync<T>`, `ScheduleAsync`,
`RemoveRecurringAsync`. The lower-level `IHangfireJobService` (`Asdamir.Core.Contracts`) takes a method-call
expression instead: `Enqueue<T>(x => x.Run())`, `Schedule<T>(…, delay)`, `Recurring<T>(jobId, x => x.Run(), cron)`.

## Per-app isolation (multi-company)

When several apps share one company's Hangfire schema, configure `HangfireJobsOptions` so each app
stays isolated (per the AppManagement multi-company design):

- **`AppQueue`** (e.g. the app's `Code`) — enqueued, **delayed (scheduled)** and recurring jobs all route
  to this queue and the app's worker listens only on it, so one app's job surge can't starve another and
  another app's worker never picks up this app's delayed job.
- **`RecurringJobIdPrefix`** — recurring ids become `{prefix}:{jobId}`, so two apps can both define
  e.g. `daily-cleanup` without colliding. `RemoveRecurringAsync` applies the same prefix: pass either the
  id you gave `RecurringAsync` or the effective (already prefixed) id it returned — the prefix is never
  applied twice.

Both default to empty → Hangfire's `default` queue (unchanged single-app behaviour). Each generated
app runs its own Hangfire server; cross-company isolation is automatic (separate company DB =
separate schema).

## Monitoring

The AdminConsole surfaces job state (enqueued/processing/succeeded/failed) and lets operators requeue or delete jobs — it observes only and hosts no workers itself.

## See also

- [Transactional Outbox](outbox.md) — for reliable message delivery, prefer the outbox over ad-hoc jobs
