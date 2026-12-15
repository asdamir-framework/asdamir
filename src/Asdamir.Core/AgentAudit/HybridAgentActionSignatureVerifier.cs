// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Security.Cryptography;

namespace Asdamir.Core.AgentAudit;

/// <summary>
/// Verifies <see cref="AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65"/> signatures: Valid only when BOTH halves
/// verify.
/// </summary>
/// <remarks>
/// Order of decisions: no signature → Unsigned; no usable key, another algorithm, or a key that does not decode
/// to a P-256 key and an ML-DSA-65 key → KeyUnavailable; a signature that does not decode → Invalid; the ECDSA
/// half fails → Invalid (checked on every platform); no ML-DSA on this platform → KeyUnavailable (half a hybrid
/// signature is not a verified record); the ML-DSA half fails → Invalid; otherwise Valid.
/// </remarks>
public sealed class HybridAgentActionSignatureVerifier : IAgentActionSignatureVerifier
{
    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <inheritdoc />
    public AgentSignatureState Verify(
        ReadOnlySpan<byte> canonicalPrefix,
        AgentActionSignature? signature,
        AgentSigningKey? key,
        DateTime signedAtUtc)
    {
        if (signature is null || signature.Value.Length == 0)
            return AgentSignatureState.Unsigned;

        if (key is null || !key.IsUsableAt(signedAtUtc))
            return AgentSignatureState.KeyUnavailable;

        if (!string.Equals(signature.Algorithm, AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65, StringComparison.Ordinal)
            || !string.Equals(key.Algorithm, AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65, StringComparison.Ordinal))
        {
            return AgentSignatureState.KeyUnavailable;
        }

        if (!HybridAgentSignature.TryDecodePublicKey(key.PublicKey, out var ecdsaSpki, out var mlDsaRaw))
            return AgentSignatureState.KeyUnavailable;

        using var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportSubjectPublicKeyInfo(ecdsaSpki, out var read);
            if (read != ecdsaSpki.Length || ecdsa.ExportParameters(false).Curve.Oid?.Value != P256Oid)
                return AgentSignatureState.KeyUnavailable;
        }
        catch (CryptographicException)
        {
            return AgentSignatureState.KeyUnavailable;
        }

        if (!HybridAgentSignature.TryDecodeSignature(signature.Value, out var ecdsaSig, out var mlDsaSig)
            || ecdsaSig.Length != HybridAgentSignature.EcdsaSignatureLength
            || mlDsaSig.Length != MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes)
        {
            return AgentSignatureState.Invalid;
        }

        if (!ecdsa.VerifyData(
                HybridAgentSignature.EcdsaMessage(canonicalPrefix), ecdsaSig,
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        {
            return AgentSignatureState.Invalid;
        }

        // The classical half holds; the post-quantum half cannot be checked HERE. Not "valid".
        if (!MLDsa.IsSupported)
            return AgentSignatureState.KeyUnavailable;

        using var mlDsa = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa65, mlDsaRaw);
        return mlDsa.VerifyData(canonicalPrefix, mlDsaSig, HybridAgentSignature.LabelBytes)
            ? AgentSignatureState.Valid
            : AgentSignatureState.Invalid;
    }
}
