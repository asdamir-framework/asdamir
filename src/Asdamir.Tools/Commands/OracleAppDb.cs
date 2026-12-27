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
/// What <c>rollback</c> does in a generated app's OWN database when that database is Oracle: the Oracle form
/// of the table / procedure / journal steps <see cref="RollbackCommand"/> runs on SQL Server.
/// </summary>
/// <remarks>
/// Oracle commits at every DROP, so the steps cannot be one transaction as they are on SQL Server. They are
/// ordered and written so that a run stopped half way is finished by running the command again: every DROP is
/// <c>IF EXISTS</c>, and the journal rows — the evidence that the table is this entity's — go last.
/// </remarks>
internal static class OracleAppDb
{
    /// <summary>The five procedures <c>new entity</c> writes for a table.</summary>
    internal static readonly string[] ProcedureSuffixes = ["_GetById", "_List", "_Insert", "_Update", "_Delete"];

    // The journal's rows for this entity's create and seed scripts. '_' is a wildcard in LIKE, hence the escape.
    private const string JournalFilter =
        @"(Id LIKE '%\_\_create\_' || :p || '.sql' ESCAPE '\' OR Id LIKE '%\_\_seed\_' || :p || '.sql' ESCAPE '\')";

    /// <summary>Whether the entity's table exists, and how many journal rows record its create/seed scripts.</summary>
    /// <param name="connection">The app database's connection string.</param>
    /// <param name="plural">The table name.</param>
    /// <param name="pluralLower">The table name in lower case, as migration file names carry it.</param>
    public static async Task<(bool tableExists, int journalRows)> ProbeAsync(string connection, string plural, string pluralLower)
    {
        await using var conn = new OracleConnection(connection); // audit-lint:ignore AUD002
        await conn.OpenAsync();

        await using var table = conn.CreateCommand();
        table.BindByName = true;
        // Compared exactly: the catalog holds a plain name in upper case and a quoted one as written.
        table.CommandText = "SELECT COUNT(*) FROM user_tables WHERE NLSSORT(table_name, 'NLS_SORT=BINARY') = NLSSORT(:t, 'NLS_SORT=BINARY')";
        table.Parameters.Add("t", OracleNames.CatalogName(plural));
        var tableExists = Convert.ToInt32(await table.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;

        var journalRows = 0;
        if (await JournalExistsAsync(conn))
        {
            await using var journal = conn.CreateCommand();
            journal.BindByName = true;
            journal.CommandText = $"SELECT COUNT(*) FROM {DbApplyOracle.JournalTable} WHERE {JournalFilter}";
            journal.Parameters.Add("p", pluralLower);
            journalRows = Convert.ToInt32(await journal.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        }
        return (tableExists, journalRows);
    }

    /// <summary>
    /// Removes the entity from the app's database: optionally its five procedures and its table, always its
    /// create/seed journal rows.
    /// </summary>
    /// <param name="connection">The app database's connection string.</param>
    /// <param name="plural">The table name (already validated as an identifier).</param>
    /// <param name="pluralLower">The table name in lower case.</param>
    /// <param name="dropTable">False keeps the table and its procedures (see <see cref="RollbackCommand.DecideTableDrop"/>).</param>
    public static async Task RemoveAsync(string connection, string plural, string pluralLower, bool dropTable)
    {
        await using var conn = new OracleConnection(connection); // audit-lint:ignore AUD002
        await conn.OpenAsync();

        if (dropTable)
        {
            foreach (var statement in DropStatements(plural))
            {
                await using var drop = conn.CreateCommand();
                drop.CommandText = statement;
                await drop.ExecuteNonQueryAsync();
            }
        }

        if (!await JournalExistsAsync(conn)) return;
        await using var tx = conn.BeginTransaction();
        await using var journal = conn.CreateCommand();
        journal.Transaction = tx;
        journal.BindByName = true;
        journal.CommandText = $"DELETE FROM {DbApplyOracle.JournalTable} WHERE {JournalFilter}";
        journal.Parameters.Add("p", pluralLower);
        await journal.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    /// <summary>The DROP statements for an entity's procedures and table, procedures first.</summary>
    /// <param name="plural">The table name (already validated as an identifier).</param>
    internal static IReadOnlyList<string> DropStatements(string plural)
    {
        var statements = new List<string>();
        foreach (var suffix in ProcedureSuffixes) statements.Add($"DROP PROCEDURE IF EXISTS {plural}{suffix}");
        statements.Add($"DROP TABLE IF EXISTS {OracleNames.Identifier(plural)}");
        return statements;
    }

    // ── Free mode: the page's menu, permission and texts live in the app's OWN schema ──────────────────
    // The texts the free-mode page seed writes: Page.<Name>.Title, Page.<Name>.Item, Field.<Name>.<field> and the menu label
    // Menu.<Plural>. '_' is a wildcard in LIKE, so it is escaped: Field.Order_Line.* is not Field.OrderXLine.*.
    private const string FreeTextFilter = @"(Key = :pageKey OR Key = :itemKey OR Key LIKE :fieldPrefix ESCAPE '\' OR Key = :menuKey)";
    private const string FreeJournalFilter =
        @"(Id LIKE '%\_\_freemode\_menu\_' || :p || '.sql' ESCAPE '\' OR Id LIKE '%\_\_freemode\_localize\_' || :p || '.sql' ESCAPE '\')";

    private static void AddFreeTextBinds(OracleCommand cmd, string name, string plural)
    {
        cmd.Parameters.Add("pageKey", OracleDbType.NVarchar2).Value = $"Page.{name}.Title";
        cmd.Parameters.Add("itemKey", OracleDbType.NVarchar2).Value = $"Page.{name}.Item";   // since Tools 2.49.0
        cmd.Parameters.Add("fieldPrefix", OracleDbType.NVarchar2).Value = $"Field.{name.Replace("_", "\\_", StringComparison.Ordinal)}.%";
        cmd.Parameters.Add("menuKey", OracleDbType.NVarchar2).Value = $"Menu.{plural}";
    }

    private static void AddPermissionBinds(OracleCommand cmd, string viewPerm, string managePerm)
    {
        cmd.Parameters.Add("v", OracleDbType.NVarchar2).Value = viewPerm;
        cmd.Parameters.Add("m", OracleDbType.NVarchar2).Value = managePerm;   // since Tools 2.59.0
    }

    private static async Task<int> CountAsync(OracleConnection conn, OracleTransaction? tx, string sql, Action<OracleCommand> bind)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.BindByName = true;
        cmd.CommandText = sql;
        bind(cmd);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>What a free-mode feature has in the app's own schema: its permission, menus, texts and seed-journal rows.</summary>
    /// <param name="connection">The app database's connection string.</param>
    /// <param name="name">The entity name.</param>
    /// <param name="plural">Its plural (the table and the menu label's key).</param>
    /// <param name="pluralLower">The plural in lower case.</param>
    /// <param name="viewPerm">The permission that opens the page.</param>
    /// <param name="managePerm">The permission that opens its writes (the same code when the feature has none of its own).</param>
    public static async Task<(int perm, int menu, int loc, int journal)> ProbeFreeSeedsAsync(string connection, string name, string plural, string pluralLower, string viewPerm, string managePerm)
    {
        try
        {
            await using var conn = new OracleConnection(connection); // audit-lint:ignore AUD002
            await conn.OpenAsync();
            var perm = await CountAsync(conn, null, "SELECT COUNT(*) FROM Permissions WHERE Name IN (:v, :m)", c => AddPermissionBinds(c, viewPerm, managePerm));
            var menu = await CountAsync(conn, null, "SELECT COUNT(*) FROM Menus WHERE PermissionId IN (SELECT Id FROM Permissions WHERE Name IN (:v, :m))", c => AddPermissionBinds(c, viewPerm, managePerm));
            var loc = await CountAsync(conn, null, $"SELECT COUNT(*) FROM LocalizationResource WHERE {FreeTextFilter}", c => AddFreeTextBinds(c, name, plural));
            var journal = await JournalExistsAsync(conn)
                ? await CountAsync(conn, null, $"SELECT COUNT(*) FROM {DbApplyOracle.JournalTable} WHERE {FreeJournalFilter}", c => c.Parameters.Add("p", pluralLower))
                : 0;
            return (perm, menu, loc, journal);
        }
        catch (OracleException) { return (0, 0, 0, 0); }   // the free-mode tables are not in this schema — nothing to count
    }

    /// <summary>
    /// Removes a free-mode feature's menu, permission, grants, texts and seed-journal rows from the app's own
    /// schema — rows only, so (unlike the table step) it IS one transaction: all of it or none.
    /// </summary>
    /// <param name="connection">The app database's connection string.</param>
    /// <param name="name">The entity name.</param>
    /// <param name="plural">Its plural.</param>
    /// <param name="pluralLower">The plural in lower case.</param>
    /// <param name="viewPerm">The permission that opens the page.</param>
    /// <param name="managePerm">The permission that opens its writes (the same code when the feature has none of its own).</param>
    public static async Task RemoveFreeSeedsAsync(string connection, string name, string plural, string pluralLower, string viewPerm, string managePerm)
    {
        await using var conn = new OracleConnection(connection); // audit-lint:ignore AUD002
        await conn.OpenAsync();
        await using var tx = conn.BeginTransaction();

        async Task RunAsync(string sql, Action<OracleCommand> bind)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.BindByName = true;
            cmd.CommandText = sql;
            bind(cmd);
            await cmd.ExecuteNonQueryAsync();
        }
        void Perm(OracleCommand c) => AddPermissionBinds(c, viewPerm, managePerm);

        // Children first: a user's own view of the menu, the role grants, the menu, then the two permissions.
        await RunAsync("DELETE FROM UserMenuPermissions WHERE MenuId IN (SELECT m.Id FROM Menus m JOIN Permissions p ON p.Id = m.PermissionId WHERE p.Name IN (:v, :m))", Perm);
        await RunAsync("DELETE FROM RolePermissions WHERE PermissionId IN (SELECT Id FROM Permissions WHERE Name IN (:v, :m))", Perm);
        await RunAsync("DELETE FROM Menus WHERE PermissionId IN (SELECT Id FROM Permissions WHERE Name IN (:v, :m))", Perm);
        await RunAsync("DELETE FROM Permissions WHERE Name IN (:v, :m)", Perm);
        await RunAsync($"DELETE FROM LocalizationResource WHERE {FreeTextFilter}", c => AddFreeTextBinds(c, name, plural));
        if (await JournalExistsAsync(conn))
            await RunAsync($"DELETE FROM {DbApplyOracle.JournalTable} WHERE {FreeJournalFilter}", c => c.Parameters.Add("p", pluralLower));
        await tx.CommitAsync();
    }

    private static async Task<bool> JournalExistsAsync(OracleConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.BindByName = true;
        cmd.CommandText = "SELECT COUNT(*) FROM user_tables WHERE table_name = :t";
        cmd.Parameters.Add("t", DbApplyOracle.JournalTable.ToUpperInvariant());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }
}
