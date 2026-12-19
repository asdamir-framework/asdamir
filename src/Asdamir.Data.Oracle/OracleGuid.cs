// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

namespace Asdamir.Data.Oracle;

/// <summary>
/// How a <see cref="Guid"/> is stored in Oracle: <c>RAW(16)</c>, bytes in the order the text form shows them
/// (big-endian), so <c>RAWTOHEX(col)</c> is the Guid without its dashes and a seed script can write
/// <c>HEXTORAW('0F8FAD5BD9CB469FA16570867728950E')</c> for <c>0f8fad5b-d9cb-469f-a165-70867728950e</c>.
/// This order is a stored contract: changing it would make every stored id name a different Guid.
/// </summary>
public static class OracleGuid
{
    /// <summary>The 16 bytes stored for <paramref name="value"/>.</summary>
    /// <param name="value">The Guid to store.</param>
    /// <returns>Its bytes, big-endian.</returns>
    public static byte[] ToRaw(Guid value) => value.ToByteArray(bigEndian: true);

    /// <summary>The Guid a stored <c>RAW(16)</c> value names.</summary>
    /// <param name="raw">Exactly 16 bytes as written by <see cref="ToRaw"/>.</param>
    /// <returns>The Guid.</returns>
    public static Guid FromRaw(byte[] raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (raw.Length != 16) throw new ArgumentException($"A stored Guid is 16 bytes; got {raw.Length}.", nameof(raw));
        return new Guid(raw, bigEndian: true);
    }
}
