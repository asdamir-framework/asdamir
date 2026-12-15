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
/// Verifies <see cref="AgentSignatureAlgorithms.MlDsa65"/> signatures. Same order of decisions as
/// <see cref="EcdsaP256AgentActionSignatureVerifier"/>; on a platform without ML-DSA a signed record is
/// <see cref="AgentSignatureState.KeyUnavailable"/> — it was not checked, which is not a failure.
/// </summary>
public sealed class MlDsa65AgentActionSignatureVerifier : IAgentActionSignatureVerifier
{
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

        if (!string.Equals(signature.Algorithm, AgentSignatureAlgorithms.MlDsa65, StringComparison.Ordinal)
            || !string.Equals(key.Algorithm, AgentSignatureAlgorithms.MlDsa65, StringComparison.Ordinal))
        {
            return AgentSignatureState.KeyUnavailable;
        }

        // Not checkable HERE. The same record verifies on a platform that has ML-DSA.
        if (!MLDsa.IsSupported)
            return AgentSignatureState.KeyUnavailable;

        // The registry entry must be an ML-DSA-65 key; anything else blames the registry, not the record.
        if (!MlDsa65PublicKey.TryReadSubjectPublicKeyInfo(key.PublicKey, out var raw))
            return AgentSignatureState.KeyUnavailable;

        using (var publicKey = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa65, raw))
        {
            if (signature.Value.Length != MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes)
                return AgentSignatureState.Invalid;

            return publicKey.VerifyData(canonicalPrefix, signature.Value)
                ? AgentSignatureState.Valid
                : AgentSignatureState.Invalid;
        }
    }
}
