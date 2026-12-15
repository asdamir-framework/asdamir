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
/// The stored forms of a <see cref="AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65"/> key and signature, and
/// the bytes each half signs.
/// </summary>
/// <remarks>
/// <para><b>Public key</b> (what <c>AgentSigningKeys.PublicKey</c> stores): DER
/// <c>SEQUENCE { ecdsaP256Spki, mlDsa65Spki }</c> — the two SubjectPublicKeyInfo forms each single algorithm
/// already registers, in that order. About 2070 bytes.</para>
/// <para><b>Signature</b>: DER <c>SEQUENCE { OCTET STRING ecdsa, OCTET STRING mlDsa }</c> — the 64-byte IEEE
/// P1363 ECDSA signature and the 3309-byte ML-DSA-65 signature.</para>
/// <para><b>What is signed.</b> ECDSA (SHA-256) signs <c><see cref="Label"/> ‖ 0x00 ‖ canonical prefix</c>;
/// ML-DSA-65 signs the canonical prefix with <see cref="Label"/> as its FIPS 204 context. The label separates
/// the halves from single-algorithm signatures over the same record, so a half cut out of a hybrid record does
/// not verify as an <c>ecdsa-p256-sha256</c> or <c>ml-dsa-65</c> record.</para>
/// <para>Our own format, not the IETF composite-signature draft: that draft is still changing and .NET's
/// <c>CompositeMLDsa</c> that implements it is marked for evaluation; a stored contract is not bound to
/// either. Plain DER of two standard parts can be read by any ASN.1 library.</para>
/// </remarks>
public static class HybridAgentSignature
{
    /// <summary>The domain label both halves sign under (ASCII, version-tagged).</summary>
    public const string Label = "asdamir/agent-action/hybrid/v1";

    /// <summary>Length of an ECDSA P-256 signature in IEEE P1363 form.</summary>
    public const int EcdsaSignatureLength = 64;

    /// <summary>The label's bytes (ASCII of <see cref="Label"/>) — the ML-DSA context.</summary>
    public static ReadOnlySpan<byte> LabelBytes => "asdamir/agent-action/hybrid/v1"u8;

    /// <summary>The bytes the ECDSA half signs: <see cref="Label"/>, a zero byte, then the canonical prefix.</summary>
    /// <param name="canonicalPrefix">The record's canonical bytes.</param>
    /// <returns>A new array.</returns>
    public static byte[] EcdsaMessage(ReadOnlySpan<byte> canonicalPrefix)
    {
        var message = new byte[LabelBytes.Length + 1 + canonicalPrefix.Length];
        LabelBytes.CopyTo(message);
        canonicalPrefix.CopyTo(message.AsSpan(LabelBytes.Length + 1));
        return message;
    }

    /// <summary>Builds the public key to register for a hybrid agent key.</summary>
    /// <param name="ecdsaP256Spki">The ECDSA P-256 key's SPKI (<c>ECDsa.ExportSubjectPublicKeyInfo()</c>).</param>
    /// <param name="mlDsa65RawPublicKey">The raw 1952-byte ML-DSA-65 key (<c>MLDsa.ExportMLDsaPublicKey()</c>).</param>
    /// <returns>The DER bytes to store with <c>Algo = 'ecdsa-p256+ml-dsa-65'</c>.</returns>
    /// <exception cref="ArgumentException">Either part is not well-formed DER of the expected size.</exception>
    public static byte[] EncodePublicKey(ReadOnlySpan<byte> ecdsaP256Spki, ReadOnlySpan<byte> mlDsa65RawPublicKey)
    {
        var mlDsaSpki = MlDsa65PublicKey.ToSubjectPublicKeyInfo(mlDsa65RawPublicKey);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            try
            {
                writer.WriteEncodedValue(ecdsaP256Spki);
            }
            catch (ArgumentException ex)
            {
                throw new ArgumentException("The ECDSA key is not a single DER value.", nameof(ecdsaP256Spki), ex);
            }
            writer.WriteEncodedValue(mlDsaSpki);
        }
        return writer.Encode();
    }

    /// <summary>Splits a stored hybrid public key into its two parts. Reads only; imports nothing.</summary>
    /// <param name="publicKey">The stored DER bytes.</param>
    /// <param name="ecdsaP256Spki">The ECDSA part as stored (SPKI DER), when the result is true.</param>
    /// <param name="mlDsa65RawPublicKey">The raw ML-DSA-65 key, when the result is true.</param>
    /// <returns>True for exactly two parts with no trailing data, the second a valid ML-DSA-65 SPKI.</returns>
    /// <remarks>The ECDSA part is checked by importing it (it must be a P-256 key) — that is the verifier's job.</remarks>
    public static bool TryDecodePublicKey(ReadOnlySpan<byte> publicKey, out byte[] ecdsaP256Spki, out byte[] mlDsa65RawPublicKey)
    {
        ecdsaP256Spki = [];
        mlDsa65RawPublicKey = [];
        try
        {
            var reader = new AsnReader(publicKey.ToArray(), AsnEncodingRules.DER);
            var parts = reader.ReadSequence();
            var ecdsa = parts.ReadEncodedValue().ToArray();
            var mlDsa = parts.ReadEncodedValue();
            if (parts.HasData || reader.HasData) return false;
            if (!MlDsa65PublicKey.TryReadSubjectPublicKeyInfo(mlDsa.Span, out var raw)) return false;
            ecdsaP256Spki = ecdsa;
            mlDsa65RawPublicKey = raw;
            return true;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>Joins the two halves into the stored signature.</summary>
    /// <param name="ecdsa">The 64-byte ECDSA signature.</param>
    /// <param name="mlDsa">The 3309-byte ML-DSA-65 signature.</param>
    /// <returns>The DER bytes.</returns>
    public static byte[] EncodeSignature(ReadOnlySpan<byte> ecdsa, ReadOnlySpan<byte> mlDsa)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteOctetString(ecdsa);
            writer.WriteOctetString(mlDsa);
        }
        return writer.Encode();
    }

    /// <summary>Splits a stored hybrid signature into its halves.</summary>
    /// <param name="signature">The stored DER bytes.</param>
    /// <param name="ecdsa">The ECDSA half, when the result is true.</param>
    /// <param name="mlDsa">The ML-DSA half, when the result is true.</param>
    /// <returns>True for exactly two octet strings with no trailing data. Lengths are the verifier's check.</returns>
    public static bool TryDecodeSignature(ReadOnlySpan<byte> signature, out byte[] ecdsa, out byte[] mlDsa)
    {
        ecdsa = [];
        mlDsa = [];
        try
        {
            var reader = new AsnReader(signature.ToArray(), AsnEncodingRules.DER);
            var parts = reader.ReadSequence();
            var first = parts.ReadOctetString();
            var second = parts.ReadOctetString();
            if (parts.HasData || reader.HasData) return false;
            ecdsa = first;
            mlDsa = second;
            return true;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }
}
