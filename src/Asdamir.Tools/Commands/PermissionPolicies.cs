// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

namespace Asdamir.Tools.Commands;

/// <summary>
/// Whether a generated project can answer a <c>perm:&lt;code&gt;</c> policy name. Its <c>Program.cs</c> registers
/// Asdamir.Core's permission policies (<c>AddPermissionPolicies()</c>) since Tools 2.55.0; in a project without
/// that call an <c>[Authorize(Policy = "perm:…")]</c> is an unknown policy — an error on every request — so
/// <c>new entity</c> / <c>new page</c> fall back to "any signed-in user" there and say what to add.
/// </summary>
internal static class PermissionPolicies
{
    /// <summary>True when <paramref name="projectDir"/>'s <c>Program.cs</c> calls <c>AddPermissionPolicies</c>.</summary>
    internal static bool Registered(string projectDir)
    {
        var program = Path.Combine(projectDir, "Program.cs");
        return File.Exists(program) && File.ReadAllText(program).Contains("AddPermissionPolicies(", StringComparison.Ordinal);
    }

    /// <summary>
    /// The permission that opens create, change and delete beside the one that opens the reads: the view code
    /// with its last segment replaced by <c>manage</c> (<c>orders.view</c> → <c>orders.manage</c>) — the naming
    /// the management console uses for its own pages. A code that does not end in <c>.view</c> has no such pair
    /// and is answered unchanged: it opens the writes too.
    /// </summary>
    internal static string ManageCodeFor(string permission)
        => permission.EndsWith(".view", StringComparison.Ordinal) ? permission[..^"view".Length] + "manage" : permission;

    /// <summary>The line printed when the permission could not be required.</summary>
    internal static string MissingNote(string permission) =>
        $"This project's Program.cs does not call builder.Services.AddPermissionPolicies(), so '{permission}' is NOT required here: " +
        "any signed-in user can use what was generated. Add the call (Asdamir.Core.Authorization) and generate again, or set the policy by hand.";
}
