// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Asdamir.Data.Oracle.Internal;

/// <summary>
/// A parameter as the caller describes it (name, value, direction, <see cref="DbType"/>). It is not an Oracle
/// parameter: the driver refuses some of what callers legitimately set (<see cref="DbType.Guid"/>), so the
/// translation happens once, when the command runs.
/// </summary>
internal sealed class AdapterParameter : DbParameter
{
    public override DbType DbType { get; set; } = DbType.Object;
    internal bool DbTypeSet { get; private set; }
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
    public override bool IsNullable { get; set; }
    [AllowNull]
    public override string ParameterName { get; set; } = string.Empty;
    public override int Size { get; set; }
    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;
    public override bool SourceColumnNullMapping { get; set; }
    public override object? Value { get; set; }
    public override void ResetDbType() { DbType = DbType.Object; DbTypeSet = false; }

    /// <summary>The name without the <c>@</c> / <c>:</c> a caller may have written.</summary>
    internal string BareName => ParameterName.TrimStart('@', ':');
}

internal sealed class AdapterParameterCollection : DbParameterCollection
{
    private readonly List<AdapterParameter> _items = [];

    internal IReadOnlyList<AdapterParameter> Items => _items;

    public override int Count => _items.Count;
    public override object SyncRoot => ((ICollection)_items).SyncRoot;

    public override int Add(object value) { _items.Add((AdapterParameter)value); return _items.Count - 1; }
    public override void AddRange(Array values) { foreach (var v in values) Add(v!); }
    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((AdapterParameter)value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((AdapterParameter)value);
    public override int IndexOf(string parameterName)
        => _items.FindIndex(p => string.Equals(p.ParameterName, parameterName, StringComparison.OrdinalIgnoreCase));
    public override void Insert(int index, object value) => _items.Insert(index, (AdapterParameter)value);
    public override void Remove(object value) => _items.Remove((AdapterParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName) { var i = IndexOf(parameterName); if (i >= 0) _items.RemoveAt(i); }
    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName)
        => _items[IndexOf(parameterName) is var i and >= 0 ? i : throw new ArgumentException($"No parameter named '{parameterName}'.", nameof(parameterName))];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = (AdapterParameter)value;
    protected override void SetParameter(string parameterName, DbParameter value)
    {
        var i = IndexOf(parameterName);
        if (i >= 0) _items[i] = (AdapterParameter)value; else _items.Add((AdapterParameter)value);
    }
}
