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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asdamir.Core.ErrorHandling.Http;

/// <summary>
/// Gives a refusal a controller answers the ordinary way — <c>NotFound()</c>, <c>Conflict()</c>,
/// <c>ValidationProblem(ModelState)</c>, or the validation answer the framework writes before the action runs —
/// a sentence in the caller's language. ASP.NET Core titles such an answer in English whatever the caller
/// speaks ("Not Found", "One or more validation errors occurred."), and a page that shows the answer's title
/// then shows that. This filter replaces the title with the text of <c>error.&lt;key&gt;</c>, read the same
/// way and in the same language as <see cref="GlobalExceptionMiddleware"/> does for an unhandled exception,
/// and adds <c>errorKey</c> and <c>userLanguage</c> to the answer. Status, detail and the per-field
/// <c>errors</c> are left as they are.
/// <para>Only a title the framework wrote is replaced: an answer that already carries an <c>errorKey</c>, or
/// whose title the application set itself (<c>Problem(title: …)</c>), is not touched. Nothing is replaced when
/// no <see cref="ILocalizationService"/> is registered or neither the key's text nor the generic one is found.</para>
/// <para>Register it with <c>AddProblemDetailsTexts()</c>. It reads results of MVC controllers; an answer a
/// minimal-API endpoint writes does not pass through it.</para>
/// </summary>
public sealed class ProblemDetailsTextFilter : IAsyncAlwaysRunResultFilter
{
    /// <summary>The key for an answer that failed validation (<c>error.validation.failed</c>).</summary>
    public const string ValidationFailedKey = "validation.failed";
    /// <summary>The key for a 400 that is not a validation answer (<c>error.error.bad.request</c>).</summary>
    public const string BadRequestKey = "error.bad.request";
    /// <summary>The key for a 401 (<c>error.auth.unauthorized</c>).</summary>
    public const string UnauthorizedKey = "auth.unauthorized";
    /// <summary>The key for a 403 (<c>error.auth.forbidden</c>).</summary>
    public const string ForbiddenKey = "auth.forbidden";
    /// <summary>The key for a 404 (<c>error.error.not.found</c>).</summary>
    public const string NotFoundKey = "error.not.found";
    /// <summary>The key for a 409 (<c>error.error.conflict</c>).</summary>
    public const string ConflictKey = "error.conflict";
    /// <summary>The key for a 5xx answer (<c>error.error.internal.server</c>).</summary>
    public const string ServerErrorKey = "error.internal.server";
    /// <summary>The key for any other refusal (<c>error.error.generic</c>).</summary>
    public const string GenericKey = "error.generic";

    private static readonly string FrameworkValidationTitle = new ValidationProblemDetails().Title ?? string.Empty;

    private readonly ApiBehaviorOptions _api;
    private readonly ILogger<ProblemDetailsTextFilter> _logger;

    /// <summary>Takes the framework's own table of status titles, to tell its titles from the application's.</summary>
    /// <param name="api">The API behaviour options (their <c>ClientErrorMapping</c> holds the framework's titles).</param>
    /// <param name="logger">Receives a warning when a text lookup fails.</param>
    public ProblemDetailsTextFilter(IOptions<ApiBehaviorOptions> api, ILogger<ProblemDetailsTextFilter> logger)
    {
        ArgumentNullException.ThrowIfNull(api);
        _api = api.Value;
        _logger = logger;
    }

    /// <summary>The error key for a refusal with this status; <paramref name="validation"/> says it is a validation answer.</summary>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <param name="validation">Whether the answer is a validation problem.</param>
    /// <returns>The key, without the <c>error.</c> prefix its text is stored under.</returns>
    public static string KeyFor(int status, bool validation)
    {
        if (validation) return ValidationFailedKey;
        if (status >= 500) return ServerErrorKey;
        return status switch
        {
            StatusCodes.Status400BadRequest => BadRequestKey,
            StatusCodes.Status401Unauthorized => UnauthorizedKey,
            StatusCodes.Status403Forbidden => ForbiddenKey,
            StatusCodes.Status404NotFound => NotFoundKey,
            StatusCodes.Status409Conflict => ConflictKey,
            StatusCodes.Status422UnprocessableEntity => ValidationFailedKey,
            _ => GenericKey,
        };
    }

    /// <inheritdoc/>
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (context.Result is ObjectResult { Value: ProblemDetails problem } result
            && !problem.Extensions.ContainsKey("errorKey"))
        {
            var status = problem.Status ?? result.StatusCode ?? context.HttpContext.Response.StatusCode;
            if (status >= 400 && IsFrameworkTitle(problem, status))
            {
                var texts = context.HttpContext.RequestServices.GetService<ILocalizationService>();
                if (texts is not null)
                {
                    var key = KeyFor(status, problem is ValidationProblemDetails);
                    var language = ErrorTexts.LanguageOf(context.HttpContext);
                    var text = await ErrorTexts.FindAsync(texts, language, key, _logger);
                    if (text is not null)
                    {
                        problem.Title = text;
                        problem.Extensions["errorKey"] = key;
                        problem.Extensions["userLanguage"] = language;
                    }
                }
            }
        }

        await next();
    }

    // A title nobody chose: none, the framework's validation title, or the framework's title for the status.
    private bool IsFrameworkTitle(ProblemDetails problem, int status)
    {
        if (string.IsNullOrWhiteSpace(problem.Title)) return true;
        if (problem is ValidationProblemDetails && string.Equals(problem.Title, FrameworkValidationTitle, StringComparison.Ordinal)) return true;
        return _api.ClientErrorMapping.TryGetValue(status, out var known) && string.Equals(problem.Title, known.Title, StringComparison.Ordinal);
    }
}
