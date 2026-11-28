// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using Asdamir.Web.UI.Services;

namespace Asdamir.Web.Localization;

/// <summary>
/// Gives the framework's own UI components (barcode scanner, text recognition, phone input, …) their text
/// from the application's DB-backed localization: an <see cref="IComponentLocalizer"/> that answers from
/// <see cref="ApiStringLocalizer"/>.
/// <para>
/// A key that is not seeded comes back as the key itself — the contract of
/// <see cref="IComponentLocalizer"/> — and the component then shows its built-in English text. Without this
/// registration a component has no host localizer at all and shows English in every culture.
/// </para>
/// <para>
/// Register it next to <see cref="ApiStringLocalizer"/>:
/// <c>services.AddSingleton&lt;IComponentLocalizer, ApiComponentLocalizer&gt;()</c>. Apps from
/// <c>asdamir new app</c> do. The component keys are seeded by the control plane for every managed app, and by
/// the free-mode seed in a self-contained app.
/// </para>
/// </summary>
public sealed class ApiComponentLocalizer : IComponentLocalizer
{
    private readonly ApiStringLocalizer _localizer;

    /// <summary>Creates the adapter over the application's string localizer.</summary>
    /// <param name="localizer">The DB-backed localizer the application already uses for <c>L["Key"]</c>.</param>
    public ApiComponentLocalizer(ApiStringLocalizer localizer) => _localizer = localizer;

    /// <inheritdoc />
    public string this[string key] => _localizer[key].Value;

    /// <inheritdoc />
    public string this[string key, params object[] arguments] => _localizer[key, arguments].Value;
}
