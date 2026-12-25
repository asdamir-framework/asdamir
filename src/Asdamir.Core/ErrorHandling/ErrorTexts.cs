// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Asdamir.Core.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Asdamir.Core.ErrorHandling.Http;

/// <summary>
/// How an error answer gets its sentence — the one implementation behind <see cref="GlobalExceptionMiddleware"/>
/// (an unhandled exception) and <see cref="ProblemDetailsTextFilter"/> (a refusal a controller returned): which
/// language the caller reads, and which text stands for an error key.
/// </summary>
internal static class ErrorTexts
{
    /// <summary>The key of the generic sentence, seeded for every language.</summary>
    internal const string GenericTextKey = "error.error.generic";

    /// <summary>
    /// The caller's language: the token's <c>culture</c> / <c>preferred_language</c> claim, else the request's
    /// <c>Accept-Language</c>, else Turkish. One of <c>tr-TR</c>, <c>en-US</c>, <c>ru-RU</c>.
    /// </summary>
    internal static string LanguageOf(HttpContext context)
    {
        var claim = context.User?.FindFirst("culture")?.Value ?? context.User?.FindFirst("preferred_language")?.Value;
        return Known(claim) ?? Known(context.Request.Headers["Accept-Language"].ToString()) ?? "tr-TR";
    }

    private static string? Known(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return null;
        if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return "en-US";
        if (language.StartsWith("ru", StringComparison.OrdinalIgnoreCase)) return "ru-RU";
        if (language.StartsWith("tr", StringComparison.OrdinalIgnoreCase)) return "tr-TR";
        return null;
    }

    /// <summary>
    /// The text of <c>error.&lt;errorKey&gt;</c> in <paramref name="language"/>, else the generic sentence, else
    /// <see langword="null"/>. A lookup that throws is logged and counts as "not found" — an error answer never
    /// fails because its text could not be read.
    /// </summary>
    internal static async Task<string?> FindAsync(ILocalizationService texts, string language, string errorKey, ILogger logger)
    {
        var specific = await TryAsync(texts, language, $"error.{errorKey}", logger);
        if (!string.IsNullOrEmpty(specific)) return specific;
        var generic = await TryAsync(texts, language, GenericTextKey, logger);
        return string.IsNullOrEmpty(generic) ? null : generic;
    }

    private static async Task<string?> TryAsync(ILocalizationService texts, string language, string key, ILogger logger)
    {
        try
        {
            return await texts.GetAsync(language, key, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Asdamir.Core.ErrorHandling.GlobalException: localization lookup failed - Key={Key}, Language={Language}", key, language);
            return null;
        }
    }
}
