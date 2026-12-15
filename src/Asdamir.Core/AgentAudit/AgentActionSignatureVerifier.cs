// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

namespace Asdamir.Core.AgentAudit;

/// <summary>
/// Verifies a signature with the verifier for the algorithm the record names — ECDSA P-256, ML-DSA-65, or the hybrid of both. The
/// one a control plane or a tool should use: an agent can move to a post-quantum key without anyone changing
/// which verifier is registered.
/// </summary>
/// <remarks>An algorithm no verifier here implements is <see cref="AgentSignatureState.KeyUnavailable"/>: not checked.</remarks>
public sealed class AgentActionSignatureVerifier : IAgentActionSignatureVerifier
{
    private readonly EcdsaP256AgentActionSignatureVerifier _ecdsa = new();
    private readonly MlDsa65AgentActionSignatureVerifier _mlDsa = new();
    private readonly HybridAgentActionSignatureVerifier _hybrid = new();

    /// <inheritdoc />
    public AgentSignatureState Verify(
        ReadOnlySpan<byte> canonicalPrefix,
        AgentActionSignature? signature,
        AgentSigningKey? key,
        DateTime signedAtUtc)
    {
        if (signature is null || signature.Value.Length == 0)
            return AgentSignatureState.Unsigned;

        return signature.Algorithm switch
        {
            AgentSignatureAlgorithms.EcdsaP256Sha256 => _ecdsa.Verify(canonicalPrefix, signature, key, signedAtUtc),
            AgentSignatureAlgorithms.MlDsa65 => _mlDsa.Verify(canonicalPrefix, signature, key, signedAtUtc),
            AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65 => _hybrid.Verify(canonicalPrefix, signature, key, signedAtUtc),
            _ => AgentSignatureState.KeyUnavailable,
        };
    }
}
