// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

namespace Asdamir.Core.BackgroundRuns;

/// <summary>
/// The run CONTEXT handed to an <see cref="IBackgroundJobHandler"/> when the framework executes a run.
/// It carries everything the runner already knows about the run — its identity, tenant, input, a
/// progress sink and cancellation — in ONE object, so future additions extend the context without
/// another handler-signature break (there is deliberately no mix of loose parameters + context).
/// <para>
/// The key member is <see cref="RunId"/>: it is the same value <c>EnqueueAsync</c> returned and
/// <c>IBackgroundRunService.GetStatusAsync</c> reports, so a handler can write a two-way back-link from
/// its own business record (e.g. a domain "run" row) to the framework's <c>BackgroundRuns</c> row —
/// closing the audit/maker-checker traceability loop that a forward-reference-only design cannot.
/// </para>
/// </summary>
/// <param name="RunId">
/// The store record's run id — identical to the value <c>EnqueueAsync</c> returned and
/// <c>GetStatusAsync(runId).RunId</c> reports. Use it to persist a back-link from the handler's own
/// business record to the framework's <c>BackgroundRuns</c> row.
/// </param>
/// <param name="TenantId">
/// The tenant this run belongs to. Scoped services resolved from <see cref="Services"/> already run in
/// this tenant. A scope the handler creates ITSELF (<c>IServiceScopeFactory.CreateScope()</c>) has NO tenant,
/// and since Core 2.0 reading one throws instead of silently yielding a default — use <see cref="Services"/>.
/// </param>
/// <param name="Payload">
/// The opaque, app-defined input from <see cref="BackgroundRunRequest.Payload"/>, handed verbatim to
/// the handler (typically JSON). <c>null</c> for parameter-less jobs. The framework never inspects it.
/// </param>
/// <param name="Progress">Cheap, throttled progress sink for this run (call it per unit of work).</param>
/// <param name="CancellationToken">Cooperative cancellation for shutdown / abort — honour it.</param>
public sealed record BackgroundRunContext(
    Guid RunId,
    string TenantId,
    string? Payload,
    IProgressReporter Progress,
    CancellationToken CancellationToken)
{
    private readonly IServiceProvider? _services;

    /// <summary>
    /// The services of THIS RUN: a dependency-injection scope the runner opened for the handler, with the
    /// run's tenant already set on it, and disposed when the handler returns or throws. Resolve the run's
    /// scoped services (repositories, an engine, a unit of work) from here:
    /// <code>
    /// var engine = context.Services.GetRequiredService&lt;IMyEngine&gt;();
    /// </code>
    /// A handler is a singleton, so it must not keep anything it resolved from here past the end of
    /// <see cref="IBackgroundJobHandler.ExecuteAsync"/>. The scope is the handler's own: the runner records the
    /// run's state through a different one, so a failed unit of work here cannot prevent the failure from
    /// being recorded.
    /// <para>
    /// The runner always sets this. A context built by hand (a unit test) has none until the test supplies
    /// one — <c>new BackgroundRunContext(…) { Services = scope.ServiceProvider }</c> — and reading it before
    /// that throws <see cref="InvalidOperationException"/> rather than returning null. (Added in Core 2.3.0;
    /// before it a handler had to create a scope and set the tenant on it by hand, and a handler that forgot
    /// had every run fail after the upgrade to Core 2.0.)
    /// </para>
    /// </summary>
    /// <exception cref="InvalidOperationException">The context was built without services.</exception>
    public IServiceProvider Services
    {
        get => _services ?? throw new InvalidOperationException(
            "This BackgroundRunContext has no Services. The background-run runner sets them (Asdamir.Data 2.4.0 or later); "
            + "a context built by hand must supply them: new BackgroundRunContext(...) { Services = scope.ServiceProvider }.");
        init => _services = value ?? throw new ArgumentNullException(nameof(value));
    }

    // The compiler-written text of a record reads every public property; Services throws when it was not
    // supplied, and the payload is app data that does not belong in a log line. Print the identity only.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("RunId = ").Append(RunId).Append(", TenantId = ").Append(TenantId);
        return true;
    }
}
