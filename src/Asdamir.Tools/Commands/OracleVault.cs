// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Tools.Commands;

/// <summary>
/// What the CLI does to an AsdamirVault that runs on Oracle: the Oracle forms of the vault steps of
/// <c>rollback</c>, <c>rollback app</c> and <c>localization verify</c>. Each does what its SQL Server form does
/// and answers the same values, so the commands differ in nothing but which of the two they call.
/// </summary>
internal static class OracleVault
{
    /// <summary>The option that names the vault's product on a command that cannot read it from an app.</summary>
    public const string OptionName = "--vault-provider";

    /// <summary>Help text for <see cref="OptionName"/>.</summary>
    public const string OptionHelp =
        "The database product the AsdamirVault runs on: 'sqlserver' or 'oracle'. Default: what `new app` recorded in the app (.asdamir/template.json), else sqlserver.";

    /// <summary>
    /// Decides the vault's product: the option when given, else the app's own record, else SQL Server.
    /// </summary>
    /// <param name="option">The value of <c>--vault-provider</c>, possibly empty.</param>
    /// <param name="appRoot">The app's folder when one was found.</param>
    /// <param name="isOracle">True for Oracle.</param>
    /// <returns>False when the option names neither product (a message was written).</returns>
    public static bool TryResolve(string? option, string? appRoot, out bool isOracle)
    {
        isOracle = false;
        if (string.IsNullOrWhiteSpace(option))
        {
            isOracle = AppCommand.VaultIsOracle(appRoot);
            return true;
        }
        if (string.Equals(option, "oracle", StringComparison.OrdinalIgnoreCase)) { isOracle = true; return true; }
        if (string.Equals(option, "sqlserver", StringComparison.OrdinalIgnoreCase)) return true;
        Console.Error.WriteLine($"{OptionName} must be 'sqlserver' or 'oracle'.");
        return false;
    }

    /// <summary>Opens a connection that compares text the way the vault does (without regard to case).</summary>
    private static async Task<OracleConnection> OpenAsync(string connection)
    {
        var conn = new OracleConnection(connection);
        try
        {
            await conn.OpenAsync();
            await using var rule = conn.CreateCommand();
            rule.CommandText = "ALTER SESSION SET NLS_COMP = LINGUISTIC NLS_SORT = BINARY_CI";
            await rule.ExecuteNonQueryAsync();
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }

    private static OracleCommand Command(OracleConnection conn, string sql)
    {
        var cmd = conn.CreateCommand();
        cmd.BindByName = true;
        cmd.CommandText = sql;
        return cmd;
    }

    private static int Number(OracleParameter parameter)
        => Convert.ToInt32(parameter.Value.ToString(), System.Globalization.CultureInfo.InvariantCulture);

    // The feature's permissions of ONE app; a subquery (not a variable), because a feature has one or two.
    private const string FeaturePermissions = "SELECT Id FROM Permissions WHERE Name IN (:v, :m) AND AppId = v_app";

    /// <summary>What a feature has in the vault — every count scoped to the app.</summary>
    /// <param name="connection">The vault's connection string.</param>
    /// <param name="appCode">The app's code.</param>
    /// <param name="viewPerm">The permission that opens the page.</param>
    /// <param name="managePerm">The permission that opens its writes.</param>
    public static async Task<(bool appRegistered, int permCount, int menuCount, int grantCount)> ProbeFeatureAsync(
        string connection, string appCode, string viewPerm, string managePerm)
    {
        await using var conn = await OpenAsync(connection);
        await using var cmd = Command(conn,
            $"""
            DECLARE
              v_app RAW(16);
            BEGIN
              :registered := 0; :permissions := 0; :menus := 0; :grants := 0;
              BEGIN
                SELECT AppId INTO v_app FROM Apps WHERE Code = :code;
              EXCEPTION WHEN NO_DATA_FOUND THEN RETURN;
              END;
              :registered := 1;
              SELECT COUNT(*) INTO :permissions FROM Permissions WHERE Name IN (:v, :m) AND AppId = v_app;
              SELECT COUNT(*) INTO :menus FROM Menus WHERE PermissionId IN ({FeaturePermissions}) AND AppId = v_app;
              SELECT COUNT(*) INTO :grants FROM RolePermissions WHERE PermissionId IN ({FeaturePermissions});
            END;
            """);
        cmd.Parameters.Add("code", OracleDbType.NVarchar2).Value = appCode;
        cmd.Parameters.Add("v", OracleDbType.NVarchar2).Value = viewPerm;
        cmd.Parameters.Add("m", OracleDbType.NVarchar2).Value = managePerm;
        var registered = cmd.Parameters.Add("registered", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        var permissions = cmd.Parameters.Add("permissions", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        var menus = cmd.Parameters.Add("menus", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        var grants = cmd.Parameters.Add("grants", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        await cmd.ExecuteNonQueryAsync();
        return (Number(registered) == 1, Number(permissions), Number(menus), Number(grants));
    }

    /// <summary>
    /// Removes a feature's menu, permissions and grants from the vault — the app's own only, children first, in
    /// one transaction. Answers the number of rows removed, or -1 when the app is not registered.
    /// </summary>
    /// <param name="connection">The vault's connection string.</param>
    /// <param name="appCode">The app's code.</param>
    /// <param name="viewPerm">The permission that opens the page.</param>
    /// <param name="managePerm">The permission that opens its writes.</param>
    public static async Task<int> RemoveFeatureAsync(string connection, string appCode, string viewPerm, string managePerm)
    {
        await using var conn = await OpenAsync(connection);
        await using var tx = conn.BeginTransaction();
        await using var cmd = Command(conn,
            $"""
            DECLARE
              v_app RAW(16);
              v_count NUMBER := 0;
            BEGIN
              BEGIN
                SELECT AppId INTO v_app FROM Apps WHERE Code = :code;
              EXCEPTION WHEN NO_DATA_FOUND THEN :removed := -1; RETURN;
              END;
              DELETE FROM UserMenuPermissions WHERE MenuId IN (SELECT Id FROM Menus WHERE PermissionId IN ({FeaturePermissions}) AND AppId = v_app);
              v_count := v_count + SQL%ROWCOUNT;
              DELETE FROM RolePermissions WHERE PermissionId IN ({FeaturePermissions});
              v_count := v_count + SQL%ROWCOUNT;
              DELETE FROM Menus WHERE PermissionId IN ({FeaturePermissions}) AND AppId = v_app;
              v_count := v_count + SQL%ROWCOUNT;
              DELETE FROM Permissions WHERE Name IN (:v, :m) AND AppId = v_app;
              v_count := v_count + SQL%ROWCOUNT;
              :removed := v_count;
            END;
            """);
        cmd.Transaction = tx;
        cmd.Parameters.Add("code", OracleDbType.NVarchar2).Value = appCode;
        cmd.Parameters.Add("v", OracleDbType.NVarchar2).Value = viewPerm;
        cmd.Parameters.Add("m", OracleDbType.NVarchar2).Value = managePerm;
        var removed = cmd.Parameters.Add("removed", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return Number(removed);
    }

    /// <summary>Whether an app is registered, whether it is the console itself, and its id.</summary>
    public static async Task<(bool exists, bool isSelf, Guid appId)> ProbeAppAsync(string connection, string appCode)
    {
        await using var conn = await OpenAsync(connection);
        await using var cmd = Command(conn,
            "SELECT RAWTOHEX(AppId), CASE WHEN EnvironmentName = N'Self' THEN 1 ELSE 0 END FROM Apps WHERE Code = :code");
        cmd.Parameters.Add("code", OracleDbType.NVarchar2).Value = appCode;
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return (false, false, Guid.Empty);
        // The vault stores a Guid as its 16 bytes in the order its text shows them.
        return (true, Convert.ToInt32(reader.GetValue(1), System.Globalization.CultureInfo.InvariantCulture) == 1,
            Guid.ParseExact(reader.GetString(0), "N"));
    }

    /// <summary>
    /// Removes an app's registration and every row scoped to it, through the vault's own procedure (which
    /// refuses the console itself). Answers 1 when an app was removed, 0 when none was registered.
    /// </summary>
    public static async Task<int> PurgeAppAsync(string connection, string appCode)
    {
        await using var conn = await OpenAsync(connection);
        await using var tx = conn.BeginTransaction();
        await using var cmd = Command(conn,
            """
            DECLARE
              v_app RAW(16);
              v_rows SYS_REFCURSOR;
              v_journal NUMBER;
            BEGIN
              BEGIN
                SELECT AppId INTO v_app FROM Apps WHERE Code = :code;
              EXCEPTION WHEN NO_DATA_FOUND THEN :purged := 0; RETURN;
              END;
              App_Purge(p_appId => v_app, p_result => v_rows);
              CLOSE v_rows;
              -- The app's scripts are applied again when an app of this code is made again.
              SELECT COUNT(*) INTO v_journal FROM USER_TABLES WHERE TABLE_NAME = 'SCHEMAMIGRATIONS';
              IF v_journal > 0 THEN
                EXECUTE IMMEDIATE 'DELETE FROM SchemaMigrations WHERE SUBSTR(Id, 1, LENGTH(:p)) = :p2' USING :code || N'/', :code || N'/';
              END IF;
              :purged := 1;
            END;
            """);
        cmd.Transaction = tx;
        cmd.Parameters.Add("code", OracleDbType.NVarchar2).Value = appCode;
        var purged = cmd.Parameters.Add("purged", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return Number(purged);
    }

    /// <summary>
    /// The texts an app has in the vault, as key → languages. The app is named by its code, or by its id
    /// (a Guid in any of its usual spellings). Null when no such app is registered.
    /// </summary>
    public static async Task<(string AppId, Dictionary<string, HashSet<string>> Texts)?> LoadTextsAsync(
        string connection, string appCode, string appId)
    {
        await using var conn = await OpenAsync(connection);
        string hex;
        if (!string.IsNullOrWhiteSpace(appId))
        {
            if (!Guid.TryParse(appId, out var parsed)) throw new FormatException($"--app-id '{appId}' is not a Guid.");
            hex = parsed.ToString("N").ToUpperInvariant();
        }
        else
        {
            await using var find = Command(conn, "SELECT RAWTOHEX(AppId) FROM Apps WHERE Code = :code");
            find.Parameters.Add("code", OracleDbType.NVarchar2).Value = appCode;
            if (await find.ExecuteScalarAsync() is not string found) return null;
            hex = found;
        }

        var texts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        await using var cmd = Command(conn, "SELECT Key, Culture FROM LocalizationResource WHERE AppId = HEXTORAW(:id)");
        cmd.Parameters.Add("id", OracleDbType.Varchar2).Value = hex;
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var key = reader.GetString(0);
            if (!texts.TryGetValue(key, out var cultures)) texts[key] = cultures = new HashSet<string>(StringComparer.Ordinal);
            cultures.Add(reader.GetString(1));
        }
        return (Guid.ParseExact(hex, "N").ToString(), texts);
    }
}
