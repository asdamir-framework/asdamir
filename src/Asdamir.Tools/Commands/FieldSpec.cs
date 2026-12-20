// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

namespace Asdamir.Tools.Commands;

/// <summary>
/// A single field on a generated entity.
/// Parsed from the CLI's <c>--fields</c> argument, e.g. <c>"Name:string,Email:string?,IsActive:bool"</c>.
/// </summary>
public sealed record FieldSpec(
    string Name,
    string CSharpType,   // e.g. "string", "int", "DateTime", "bool?"
    string SqlType,      // e.g. "NVARCHAR(200)", "INT", "DATETIME2", "BIT"
    bool IsNullable,
    bool IsRequired)
{
    /// <summary>Lowercase first-character version (for parameter names).</summary>
    public string CamelCase =>
        Name.Length switch
        {
            0 => Name,
            1 => Name.ToLowerInvariant(),
            _ => char.ToLowerInvariant(Name[0]) + Name[1..],
        };

    /// <summary>The column's type on Oracle — the type <c>Asdamir.Data.Oracle</c> reads back as <see cref="CSharpType"/>.</summary>
    public string OracleType => OracleNames.ColumnType(SqlType);

    /// <summary>The type of a PL/SQL parameter that carries this column (a parameter declares no size or precision).</summary>
    public string OracleParameterType => OracleNames.ParameterType(SqlType);

    /// <summary>The column's name as an Oracle script writes it: quoted when Oracle reserves the word, plain otherwise.</summary>
    public string OracleName => OracleNames.Identifier(Name);
}

/// <summary>What the generated Oracle scripts need to know about names and types.</summary>
public static class OracleNames
{
    // Oracle's reserved words (V$RESERVED_WORDS, RESERVED = 'Y'): a table or column cannot carry one of these
    // names unless it is quoted. A quoted name is case-sensitive, so only these are quoted — every other
    // identifier stays plain (and case-insensitive).
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "ACCESS", "ADD", "ALL", "ALTER", "AND", "ANY", "AS", "ASC", "AUDIT", "BETWEEN", "BY", "CHAR", "CHECK",
        "CLUSTER", "COLUMN", "COLUMN_VALUE", "COMMENT", "COMPRESS", "CONNECT", "CREATE", "CURRENT", "DATE",
        "DECIMAL", "DEFAULT", "DELETE", "DESC", "DISTINCT", "DROP", "ELSE", "EXCLUSIVE", "EXISTS", "FILE",
        "FLOAT", "FOR", "FROM", "GRANT", "GROUP", "HAVING", "IDENTIFIED", "IMMEDIATE", "IN", "INCREMENT",
        "INDEX", "INITIAL", "INSERT", "INTEGER", "INTERSECT", "INTO", "IS", "LEVEL", "LIKE", "LOCK", "LONG",
        "MAXEXTENTS", "MINUS", "MLSLABEL", "MODE", "MODIFY", "NESTED_TABLE_ID", "NOAUDIT", "NOCOMPRESS", "NOT",
        "NOWAIT", "NULL", "NUMBER", "OF", "OFFLINE", "ON", "ONLINE", "OPTION", "OR", "ORDER", "PCTFREE",
        "PRIOR", "PUBLIC", "RAW", "RENAME", "RESOURCE", "REVOKE", "ROW", "ROWID", "ROWNUM", "ROWS", "SELECT",
        "SESSION", "SET", "SHARE", "SIZE", "SMALLINT", "START", "SUCCESSFUL", "SYNONYM", "SYSDATE", "TABLE",
        "THEN", "TO", "TRIGGER", "UID", "UNION", "UNIQUE", "UPDATE", "USER", "VALIDATE", "VALUES", "VARCHAR",
        "VARCHAR2", "VIEW", "WHENEVER", "WHERE", "WITH",
    };

    /// <summary>The identifier as an Oracle script writes it.</summary>
    /// <param name="name">A table or column name (already validated as an identifier).</param>
    public static string Identifier(string name) => Reserved.Contains(name) ? $"\"{name}\"" : name;

    /// <summary>The name as Oracle's catalog (USER_TABLES, USER_TAB_COLUMNS) stores it: a plain name in upper case, a quoted one as written.</summary>
    /// <param name="name">A table or column name (already validated as an identifier).</param>
    public static string CatalogName(string name) => Reserved.Contains(name) ? name : name.ToUpperInvariant();

    /// <summary>The Oracle column type for a generated SQL Server column type.</summary>
    /// <param name="sqlServerType">One of the types <see cref="FieldSpecParser"/> produces.</param>
    public static string ColumnType(string sqlServerType) => sqlServerType switch
    {
        "NVARCHAR(500)" => "NVARCHAR2(500)",
        "INT" => "NUMBER(10)",
        "BIGINT" => "NUMBER(19)",
        "BIT" => "NUMBER(1)",
        "DECIMAL(18, 4)" => "NUMBER(18, 4)",
        "DATETIME2" => "TIMESTAMP(7)",
        "UNIQUEIDENTIFIER" => "RAW(16)",
        _ => throw new ArgumentException($"No Oracle type is known for the column type '{sqlServerType}'."),
    };

    /// <summary>The PL/SQL parameter type for a generated SQL Server column type.</summary>
    /// <param name="sqlServerType">One of the types <see cref="FieldSpecParser"/> produces.</param>
    public static string ParameterType(string sqlServerType) => sqlServerType switch
    {
        "NVARCHAR(500)" => "NVARCHAR2",
        "INT" or "BIGINT" or "BIT" or "DECIMAL(18, 4)" => "NUMBER",
        // Not TIMESTAMP: a parameter declared TIMESTAMP rounds what it is given to microseconds.
        "DATETIME2" => "TIMESTAMP_UNCONSTRAINED",
        "UNIQUEIDENTIFIER" => "RAW",
        _ => throw new ArgumentException($"No Oracle type is known for the column type '{sqlServerType}'."),
    };
}

/// <summary>
/// Parses the comma-separated --fields argument into a list of FieldSpec.
/// </summary>
public static class FieldSpecParser
{
    private static readonly HashSet<string> ReservedFieldNames =
        new(StringComparer.OrdinalIgnoreCase) { "Id", "TenantId", "CreatedAtUtc", "UpdatedAtUtc" };

    /// <summary>
    /// Parses a <c>--fields</c> / <c>--field</c> spec. Throws <see cref="ArgumentException"/> — with a message
    /// naming the offending token — for a malformed pair, a name that is not an identifier, a reserved or
    /// duplicated name, or an unsupported type.
    /// </summary>
    /// <param name="input">The comma-separated <c>Name:type</c> list.</param>
    /// <returns>The parsed fields, names PascalCased.</returns>
    public static IReadOnlyList<FieldSpec> Parse(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return Array.Empty<FieldSpec>();

        var result = new List<FieldSpec>();
        foreach (var raw in input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split(':', 2);
            if (parts.Length != 2)
                throw new ArgumentException($"Field spec '{raw}' must be in 'Name:type' form (e.g. 'Email:string').");

            var name = parts[0].Trim();
            var rawType = parts[1].Trim();

            // The field name becomes a C# property, a SQL column, a stored-procedure parameter (@Name) and a
            // localization key segment. "Starts with a letter" (the previous rule) let `Na me`, `Total]; DROP
            // TABLE x--` and `A.B` through to all four. PascalCase is applied first, then the same identifier
            // rule the entity/app name uses.
            var pascal = PascalCase(name);
            if (!NameArgument.IsValid(pascal))
                throw new ArgumentException(
                    $"Field name '{name}' is not a valid identifier — a letter first, then letters, digits or underscores only (no spaces, dots, brackets or quotes).");

            // Columns every generated entity already has. A field with one of these names produces a duplicate
            // property (CS0102) and a duplicate column — refuse it here rather than at compile/apply time.
            if (ReservedFieldNames.Contains(pascal))
                throw new ArgumentException(
                    $"Field name '{pascal}' is reserved — every generated entity already has Id, TenantId, CreatedAtUtc and UpdatedAtUtc.");

            if (result.Any(f => string.Equals(f.Name, pascal, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Field name '{pascal}' is listed more than once.");

            var (csharpType, sqlType, isNullable) = MapType(rawType);
            // "Required" defaults to "not nullable AND not Id-like". The template uses this
            // to emit FluentValidation NotEmpty and SQL NOT NULL.
            var isRequired = !isNullable;

            result.Add(new FieldSpec(
                Name: pascal,
                CSharpType: csharpType,
                SqlType: sqlType,
                IsNullable: isNullable,
                IsRequired: isRequired));
        }
        return result;
    }

    private static (string CSharp, string Sql, bool Nullable) MapType(string raw)
    {
        var nullable = raw.EndsWith('?');
        var bare = nullable ? raw[..^1] : raw;

        var (cs, sql) = bare.ToLowerInvariant() switch
        {
            "string" => ("string", "NVARCHAR(500)"),
            "int" => ("int", "INT"),
            "long" => ("long", "BIGINT"),
            "bool" => ("bool", "BIT"),
            "decimal" => ("decimal", "DECIMAL(18, 4)"),
            // `double` was accepted here and then failed later: the generated edit dialog binds numeric fields
            // to AsdamirNumberInput, which rejects double/float at RUNTIME (binary floating point cannot hold
            // exact decimals), so the page threw the first time it was opened. Rejected up front, with the fix.
            "double" or "float" => throw new ArgumentException(
                $"Field type '{bare}' is not supported — use 'decimal' (the generated UI's number input rejects binary floating point, and a money/quantity column should not be FLOAT)."),
            "datetime" => ("DateTime", "DATETIME2"),
            "guid" => ("Guid", "UNIQUEIDENTIFIER"),
            _ => throw new ArgumentException(
                $"Unsupported field type '{bare}'. Supported: string, int, long, bool, decimal, DateTime, Guid (add ? for nullable, e.g. 'Note:string?').")
        };

        // string is reference-type so the "?" is purely a hint; non-nullable string is "string" with NOT NULL.
        if (cs == "string" && nullable) cs = "string?";
        else if (nullable && cs != "string") cs = cs + "?";

        return (cs, sql, nullable);
    }

    private static string PascalCase(string s) =>
        s.Length switch
        {
            0 => s,
            1 => s.ToUpperInvariant(),
            _ => char.ToUpperInvariant(s[0]) + s[1..],
        };
}
