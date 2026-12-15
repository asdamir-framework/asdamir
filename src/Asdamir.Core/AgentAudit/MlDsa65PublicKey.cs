// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Formats.Asn1;

namespace Asdamir.Core.AgentAudit;

/// <summary>
/// The SubjectPublicKeyInfo (SPKI) form of an ML-DSA-65 public key — what <c>AgentSigningKeys.PublicKey</c>
/// stores, as for every algorithm.
/// </summary>
/// <remarks>
/// <para>Written here rather than taken from <c>MLDsa.ImportSubjectPublicKeyInfo</c>: in .NET 10 that call is
/// marked for evaluation (SYSLIB5006), and a stored contract is not bound to an API that may change. The form
/// itself is fixed (RFC 9881): <c>SEQUENCE { SEQUENCE { OID 2.16.840.1.101.3.4.3.18 }, BIT STRING key }</c>,
/// no parameters, the 1952-byte raw key of FIPS 204. A test compares it byte for byte with the platform's own
/// encoder.</para>
/// </remarks>
public static class MlDsa65PublicKey
{
    /// <summary>The object identifier of ML-DSA-65 (NIST CSOR).</summary>
    public const string Oid = "2.16.840.1.101.3.4.3.18";

    /// <summary>Length of a raw ML-DSA-65 public key (FIPS 204).</summary>
    public const int RawLength = 1952;

    /// <summary>Wraps a raw ML-DSA-65 public key in its SPKI DER form (1974 bytes) — for registering an agent's key.</summary>
    /// <param name="rawPublicKey">The 1952-byte public key (<c>MLDsa.ExportMLDsaPublicKey()</c>).</param>
    /// <returns>The DER bytes.</returns>
    /// <exception cref="ArgumentException">The key is not 1952 bytes.</exception>
    public static byte[] ToSubjectPublicKeyInfo(ReadOnlySpan<byte> rawPublicKey)
    {
        if (rawPublicKey.Length != RawLength)
            throw new ArgumentException($"An ML-DSA-65 public key is {RawLength} bytes, not {rawPublicKey.Length}.", nameof(rawPublicKey));
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence()) writer.WriteObjectIdentifier(Oid);
            writer.WriteBitString(rawPublicKey);
        }
        return writer.Encode();
    }

    /// <summary>Reads the raw key out of an SPKI that names ML-DSA-65 — nothing else is accepted.</summary>
    /// <param name="subjectPublicKeyInfo">The stored DER bytes.</param>
    /// <param name="rawPublicKey">The 1952-byte key, when the result is true.</param>
    /// <returns>True for a well-formed ML-DSA-65 SPKI with no trailing bytes, no parameters and no unused bits.</returns>
    public static bool TryReadSubjectPublicKeyInfo(ReadOnlySpan<byte> subjectPublicKeyInfo, out byte[] rawPublicKey)
    {
        rawPublicKey = [];
        try
        {
            var reader = new AsnReader(subjectPublicKeyInfo.ToArray(), AsnEncodingRules.DER);
            var spki = reader.ReadSequence();
            var algorithm = spki.ReadSequence();
            if (algorithm.ReadObjectIdentifier() != Oid || algorithm.HasData) return false;
            var key = spki.ReadBitString(out var unusedBits);
            if (unusedBits != 0 || key.Length != RawLength || spki.HasData || reader.HasData) return false;
            rawPublicKey = key;
            return true;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }
}
