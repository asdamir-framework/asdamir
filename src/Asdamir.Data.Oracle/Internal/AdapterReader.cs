// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Collections;
using System.Data;
using System.Data.Common;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Data.Oracle.Internal;

/// <summary>
/// The driver's reader, with one difference: a column is read as the type the framework stores in it.
/// <c>RAW(16)</c> is a <see cref="Guid"/>; a whole <c>NUMBER</c> of a declared width is the SQL Server type that
/// width stands for — <c>NUMBER(1)</c> a <see cref="bool"/>, <c>NUMBER(3)</c> a <see cref="byte"/>,
/// <c>NUMBER(5)</c> a <see cref="short"/>, <c>NUMBER(10)</c> an <see cref="int"/>, <c>NUMBER(19)</c> a
/// <see cref="long"/>; a <c>NUMBER(p, s)</c> with decimals is a <see cref="decimal"/>. (The driver alone answers Int16, Int64, Decimal and Double for 1, 10, 19 and a small (p, s), and a row type with a
/// constructor — a record — is filled only when the types match exactly.) A <c>NUMBER</c> without a declared
/// width — a count, an expression — stays the driver's decimal: a procedure that returns one into a typed row
/// casts it. It owns the Oracle command that produced it.
/// </summary>
internal sealed class AdapterReader : DbDataReader
{
    private enum Kind : byte { Driver, Guid, Bool, Byte, Int16, Int32, Int64, Decimal }

    private readonly OracleDataReader _inner;
    private readonly AdapterCommand.Prepared _owner;
    private Kind[]? _kinds;

    internal AdapterReader(OracleDataReader inner, AdapterCommand.Prepared owner)
    {
        _inner = inner;
        _owner = owner;
    }

    private Kind KindOf(int ordinal)
    {
        if (_kinds is null)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var kinds = new Kind[_inner.FieldCount];
            DataTable? schema = null;
            for (var i = 0; i < kinds.Length; i++)
            {
                var type = _inner.GetDataTypeName(i);
                if (string.Equals(type, "Raw", StringComparison.OrdinalIgnoreCase))
                {
                    schema ??= _inner.GetSchemaTable();
                    if (schema is not null && Convert.ToInt32(schema.Rows[i]["ColumnSize"], inv) == 16) kinds[i] = Kind.Guid;
                }
                else if (string.Equals(type, "Number", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "Int16", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "Int32", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "Int64", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "Decimal", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(type, "Double", StringComparison.OrdinalIgnoreCase)    // the driver's name for a NUMBER(p, s) with a small p
                      || string.Equals(type, "Single", StringComparison.OrdinalIgnoreCase))
                {
                    schema ??= _inner.GetSchemaTable();
                    if (schema is null) continue;
                    var row = schema.Rows[i];
                    if (row["NumericScale"] is DBNull) continue;
                    var scale = Convert.ToInt32(row["NumericScale"], inv);
                    if (scale is > 0 and < 100) { kinds[i] = Kind.Decimal; continue; }   // NUMBER(p, s): SQL Server's DECIMAL; the driver answers Double for a small p
                    if (scale != 0) continue;
                    kinds[i] = (row["NumericPrecision"] is DBNull ? 0 : Convert.ToInt32(row["NumericPrecision"], inv)) switch
                    {
                        1 => Kind.Bool,
                        3 => Kind.Byte,
                        5 => Kind.Int16,
                        10 => Kind.Int32,
                        19 => Kind.Int64,
                        _ => Kind.Driver,
                    };
                }
            }
            _kinds = kinds;
        }
        return _kinds[ordinal];
    }

    private static object Convert_(Kind kind, object value)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return kind switch
        {
            Kind.Guid => OracleGuid.FromRaw((byte[])value),
            Kind.Bool => Convert.ToBoolean(value, inv),
            Kind.Byte => Convert.ToByte(value, inv),
            Kind.Int16 => Convert.ToInt16(value, inv),
            Kind.Int32 => Convert.ToInt32(value, inv),
            Kind.Int64 => Convert.ToInt64(value, inv),
            Kind.Decimal => Convert.ToDecimal(value, inv),
            _ => value,
        };
    }

    public override int Depth => _inner.Depth;
    public override int FieldCount => _inner.FieldCount;
    public override bool HasRows => _inner.HasRows;
    public override bool IsClosed => _inner.IsClosed;
    public override int RecordsAffected => _inner.RecordsAffected;
    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(_inner.GetOrdinal(name));

    public override Type GetFieldType(int ordinal) => KindOf(ordinal) switch
    {
        Kind.Guid => typeof(Guid),
        Kind.Bool => typeof(bool),
        Kind.Byte => typeof(byte),
        Kind.Int16 => typeof(short),
        Kind.Int32 => typeof(int),
        Kind.Int64 => typeof(long),
        Kind.Decimal => typeof(decimal),
        _ => _inner.GetFieldType(ordinal),
    };
    public override object GetValue(int ordinal)
    {
        var kind = KindOf(ordinal);
        return kind == Kind.Driver || _inner.IsDBNull(ordinal) ? _inner.GetValue(ordinal) : Convert_(kind, _inner.GetValue(ordinal));
    }
    public override Guid GetGuid(int ordinal) => OracleGuid.FromRaw((byte[])_inner.GetValue(ordinal));
    public override int GetValues(object[] values)
    {
        var n = Math.Min(values.Length, _inner.FieldCount);
        for (var i = 0; i < n; i++) values[i] = GetValue(i);
        return n;
    }

    public override bool GetBoolean(int ordinal) => Convert.ToBoolean(_inner.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    public override byte GetByte(int ordinal) => _inner.GetByte(ordinal);
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => _inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);
    public override char GetChar(int ordinal) => _inner.GetChar(ordinal);
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => _inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);
    public override string GetDataTypeName(int ordinal) => _inner.GetDataTypeName(ordinal);
    public override DateTime GetDateTime(int ordinal) => _inner.GetDateTime(ordinal);
    public override decimal GetDecimal(int ordinal) => _inner.GetDecimal(ordinal);
    public override double GetDouble(int ordinal) => _inner.GetDouble(ordinal);
    public override float GetFloat(int ordinal) => _inner.GetFloat(ordinal);
    public override short GetInt16(int ordinal) => _inner.GetInt16(ordinal);
    public override int GetInt32(int ordinal) => _inner.GetInt32(ordinal);
    public override long GetInt64(int ordinal) => _inner.GetInt64(ordinal);
    public override string GetName(int ordinal) => _inner.GetName(ordinal);
    public override int GetOrdinal(string name) => _inner.GetOrdinal(name);
    public override string GetString(int ordinal) => _inner.GetString(ordinal);
    public override bool IsDBNull(int ordinal) => _inner.IsDBNull(ordinal);
    public override DataTable? GetSchemaTable() => _inner.GetSchemaTable();
    public override IEnumerator GetEnumerator() => new DbEnumerator(this, closeReader: false);

    public override bool Read() => _inner.Read();
    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => _inner.ReadAsync(cancellationToken);
    public override bool NextResult() { _kinds = null; return _inner.NextResult(); }
    public override Task<bool> NextResultAsync(CancellationToken cancellationToken) { _kinds = null; return _inner.NextResultAsync(cancellationToken); }

    public override void Close() => _inner.Close();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            _owner.Dispose();
        }
        base.Dispose(disposing);
    }
}
