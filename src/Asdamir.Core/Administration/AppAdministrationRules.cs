// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

namespace Asdamir.Core.Administration;

/// <summary>A role of one app as the administration rules see it.</summary>
/// <param name="Code">The role's code (its name in the catalogue).</param>
/// <param name="IsActive">False for a passive role: it gives its holders nothing.</param>
/// <param name="Permissions">The permission codes the role grants.</param>
public sealed record AppAdminRole(string Code, bool IsActive, IReadOnlyCollection<string> Permissions);

/// <summary>A user of one app as the administration rules see it.</summary>
/// <param name="Id">The user's number.</param>
/// <param name="IsActive">False for a passive user: they cannot sign in.</param>
/// <param name="RoleCodes">The roles the user holds in the app (assignments in force).</param>
public sealed record AppAdminUser(int Id, bool IsActive, IReadOnlyCollection<string> RoleCodes);

/// <summary>
/// The rules that keep an app administrable by its own people, in one place: the control plane applies them
/// for a commercial app and a free-mode app's Gateway applies them for itself, so both answer the same way.
/// <para><b>What they guarantee.</b> A change made on the app's Users or Roles page never (1) takes a
/// management permission (<see cref="UsersManage"/>, <see cref="RolesManage"/>) away from the person making
/// it, (2) makes that person passive, (3) leaves the app without an active user who holds BOTH management
/// permissions, or (4) weakens the starter role <see cref="AdminRole"/>: it cannot be deleted, made passive
/// or lose a permission (it may gain one). An app's separation rules do not touch it (<see cref="SeparationOfDuties"/>).</para>
/// <para>Every method answers <c>null</c> when the change is allowed, otherwise the stable key of the
/// refusal (one of the constants below). The state passed in is the app's state BEFORE the change.</para>
/// </summary>
public static class AppAdministrationRules
{
    /// <summary>The permission that opens the app's Users page and its API.</summary>
    public const string UsersManage = "users.manage";

    /// <summary>The permission that opens the app's Roles page and its API.</summary>
    public const string RolesManage = "roles.manage";

    /// <summary>The code of the starter role <c>new app</c> seeds: full in its own app.</summary>
    public const string AdminRole = "Admin";

    /// <summary>Refusal: a person cannot make their own account passive.</summary>
    public const string SelfPassive = "appadmin.self_passive";

    /// <summary>Refusal: the change would take a management permission from the person making it.</summary>
    public const string SelfDemotion = "appadmin.self_demotion";

    /// <summary>Refusal: the change would leave the app with no active user who can manage users and roles.</summary>
    public const string LastAdmin = "appadmin.last_admin";

    /// <summary>Refusal: the starter admin role cannot be deleted or made passive.</summary>
    public const string AdminRoleProtected = "appadmin.admin_role_protected";

    /// <summary>Refusal: the starter admin role cannot lose a permission.</summary>
    public const string AdminRoleFull = "appadmin.admin_role_full";

    /// <summary>Making <paramref name="targetId"/> active or passive.</summary>
    /// <param name="users">The app's users before the change.</param>
    /// <param name="roles">The app's roles before the change.</param>
    /// <param name="callerId">The person making the change.</param>
    /// <param name="targetId">The user being changed.</param>
    /// <param name="active">The state the user gets.</param>
    /// <returns>Null when allowed, else the refusal's key.</returns>
    public static string? RefuseUserActive(IReadOnlyCollection<AppAdminUser> users, IReadOnlyCollection<AppAdminRole> roles,
        int callerId, int targetId, bool active)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(roles);
        if (active) return null;
        if (callerId == targetId) return SelfPassive;
        var after = new List<AppAdminUser>(users.Count);
        foreach (var user in users) after.Add(user.Id == targetId ? user with { IsActive = false } : user);
        return Compare(users, roles, after, roles, callerId);
    }

    /// <summary>Giving <paramref name="targetId"/> exactly the roles <paramref name="roleCodes"/>.</summary>
    /// <param name="users">The app's users before the change.</param>
    /// <param name="roles">The app's roles before the change.</param>
    /// <param name="callerId">The person making the change.</param>
    /// <param name="targetId">The user whose roles are set.</param>
    /// <param name="roleCodes">The roles the user holds afterwards.</param>
    /// <returns>Null when allowed, else the refusal's key.</returns>
    public static string? RefuseUserRoles(IReadOnlyCollection<AppAdminUser> users, IReadOnlyCollection<AppAdminRole> roles,
        int callerId, int targetId, IReadOnlyCollection<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(roleCodes);
        var after = new List<AppAdminUser>(users.Count);
        foreach (var user in users) after.Add(user.Id == targetId ? user with { RoleCodes = roleCodes } : user);
        return Compare(users, roles, after, roles, callerId);
    }

    /// <summary>Changing the role <paramref name="roleCode"/>: its state and/or its permissions.</summary>
    /// <param name="users">The app's users before the change.</param>
    /// <param name="roles">The app's roles before the change.</param>
    /// <param name="callerId">The person making the change.</param>
    /// <param name="roleCode">The role being changed.</param>
    /// <param name="active">The state the role gets; null keeps it.</param>
    /// <param name="permissions">The permissions the role grants afterwards; null keeps them.</param>
    /// <returns>Null when allowed (also for a role the app does not have), else the refusal's key.</returns>
    public static string? RefuseRoleChange(IReadOnlyCollection<AppAdminUser> users, IReadOnlyCollection<AppAdminRole> roles,
        int callerId, string roleCode, bool? active, IReadOnlyCollection<string>? permissions)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(roles);
        AppAdminRole? current = null;
        foreach (var role in roles) if (Same(role.Code, roleCode)) { current = role; break; }
        if (current is null) return null;

        if (Same(current.Code, AdminRole))
        {
            if (active == false) return AdminRoleProtected;
            if (permissions is not null)
                foreach (var held in current.Permissions)
                    if (!Holds(permissions, held)) return AdminRoleFull;
        }

        var changed = current with { IsActive = active ?? current.IsActive, Permissions = permissions ?? current.Permissions };
        var after = new List<AppAdminRole>(roles.Count);
        foreach (var role in roles) after.Add(ReferenceEquals(role, current) ? changed : role);
        return Compare(users, roles, users, after, callerId);
    }

    /// <summary>Deleting the role <paramref name="roleCode"/> (its holders lose it).</summary>
    /// <param name="users">The app's users before the change.</param>
    /// <param name="roles">The app's roles before the change.</param>
    /// <param name="callerId">The person making the change.</param>
    /// <param name="roleCode">The role being deleted.</param>
    /// <returns>Null when allowed, else the refusal's key.</returns>
    public static string? RefuseRoleDelete(IReadOnlyCollection<AppAdminUser> users, IReadOnlyCollection<AppAdminRole> roles,
        int callerId, string roleCode)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(roles);
        if (Same(roleCode, AdminRole)) return AdminRoleProtected;
        var after = new List<AppAdminRole>(roles.Count);
        foreach (var role in roles) if (!Same(role.Code, roleCode)) after.Add(role);
        return Compare(users, roles, users, after, callerId);
    }

    /// <summary>
    /// The management permissions (<see cref="UsersManage"/>, <see cref="RolesManage"/>) a user holds: through
    /// an active account and the active roles assigned to it. Zero, one or two.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="roles">The app's roles.</param>
    public static int ManagementPermissions(AppAdminUser user, IReadOnlyCollection<AppAdminRole> roles)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(roles);
        if (!user.IsActive) return 0;
        bool usersManage = false, rolesManage = false;
        foreach (var role in roles)
        {
            if (!role.IsActive || !Holds(user.RoleCodes, role.Code)) continue;
            usersManage |= Holds(role.Permissions, UsersManage);
            rolesManage |= Holds(role.Permissions, RolesManage);
        }
        return (usersManage ? 1 : 0) + (rolesManage ? 1 : 0);
    }

    // The caller keeps what they hold; an app that had a full administrator still has one.
    private static string? Compare(IReadOnlyCollection<AppAdminUser> usersBefore, IReadOnlyCollection<AppAdminRole> rolesBefore,
        IReadOnlyCollection<AppAdminUser> usersAfter, IReadOnlyCollection<AppAdminRole> rolesAfter, int callerId)
    {
        int callerBefore = 0, callerAfter = 0, fullBefore = 0, fullAfter = 0;
        foreach (var user in usersBefore)
        {
            var held = ManagementPermissions(user, rolesBefore);
            if (user.Id == callerId) callerBefore = held;
            if (held == 2) fullBefore++;
        }
        foreach (var user in usersAfter)
        {
            var held = ManagementPermissions(user, rolesAfter);
            if (user.Id == callerId) callerAfter = held;
            if (held == 2) fullAfter++;
        }
        if (callerAfter < callerBefore) return SelfDemotion;
        if (fullBefore > 0 && fullAfter == 0) return LastAdmin;
        return null;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool Holds(IReadOnlyCollection<string> codes, string code)
    {
        foreach (var held in codes) if (Same(held, code)) return true;
        return false;
    }
}
