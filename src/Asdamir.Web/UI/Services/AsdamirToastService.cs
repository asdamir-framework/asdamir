// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.Extensions.Logging;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Asdamir.Web.UI.Services;

/// <summary>
/// Default <see cref="IAsdamirToastService"/> implementation — delegates to FluentUI's
/// <see cref="INotificationService"/>. The ONE place toast code references <c>Microsoft.FluentUI.*</c>;
/// a FluentUI major reshapes this file, not the callers.
/// </summary>
public sealed class AsdamirToastService : IAsdamirToastService
{
    private readonly INotificationService _notifications;
    private readonly ILogger<AsdamirToastService>? _logger;

    /// <summary>Creates the facade over the injected FluentUI notification service.</summary>
    /// <param name="notifications">The underlying FluentUI service (registered by <c>AddFluentUIComponents</c>).</param>
    /// <param name="logger">Receives a toast that could not be shown; optional.</param>
    public AsdamirToastService(INotificationService notifications, ILogger<AsdamirToastService>? logger = null)
        => (_notifications, _logger) = (notifications, logger);

    /// <inheritdoc/>
    public void ShowSuccess(string message) => _ = ShowAsync(() => _notifications.ShowSuccessToastAsync(message));

    /// <inheritdoc/>
    public void ShowError(string message) => _ = ShowAsync(() => _notifications.ShowErrorToastAsync(message));

    /// <inheritdoc/>
    public void ShowInfo(string message) => _ = ShowAsync(() => _notifications.ShowInfoToastAsync(message));

    // FluentUI's task ends when the toast is CLOSED, so the caller never waits for it; and it fails when the
    // layout renders no toast provider. A message that was not shown must not end the page that sent it, and
    // must not vanish either: it is logged.
    private async Task ShowAsync(Func<Task> show)
    {
        try { await show(); }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "A toast could not be shown. Does the layout render <AsdamirAppProviders />?");
        }
    }
}
