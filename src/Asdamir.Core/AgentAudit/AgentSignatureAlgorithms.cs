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
/// The signature algorithm identifiers stored in the ledger's <c>SignatureAlgo</c> column.
/// </summary>
/// <remarks>
/// <para>These strings are a STORED CONTRACT, not a display label: a value written today must still be
/// interpretable by a verifier years later, so they live in one place rather than as literals scattered
/// across a signer, a verifier, a migration and a test.</para>
/// <para><b>Why ECDSA P-256 and not Ed25519.</b> Ed25519 would have been the better fit on paper —
/// deterministic, small, fast. It is <b>not available in .NET 10</b>: there is no EdDSA type in the base
/// class library, <c>curve25519</c> is not a supported named curve, and the OID resolves to nothing.
/// Measured, not assumed. Obtaining it would mean a third-party crypto dependency in BOTH
/// <c>Asdamir.Core</c> (and therefore every generated app) and <c>Asdamir.Tools</c>, whose whole reason for
/// source-linking the verifier is to avoid exactly that weight. P-256 is in the box, produces the same
/// 64-byte signature, and signs in well under a millisecond.</para>
/// <para><b>The one thing lost is determinism</b>, and its consequence is bounded: the signature sits
/// OUTSIDE the canonical body, so it affects neither the chain nor an archive's segment digest. It only
/// means a golden vector must VERIFY a signature rather than compare it byte-for-byte.</para>
/// </remarks>
public static class AgentSignatureAlgorithms
{
    /// <summary>
    /// ECDSA over NIST P-256 with SHA-256, signature in IEEE P1363 fixed-field form (64 bytes: r ‖ s).
    /// </summary>
    /// <remarks>
    /// The fixed-field form is chosen over DER on purpose: it is constant-length, so a stored signature has
    /// no parsing surface and no length ambiguity between producers.
    /// </remarks>
    public const string EcdsaP256Sha256 = "ecdsa-p256-sha256";

    /// <summary>
    /// ML-DSA-65 (FIPS 204), the post-quantum signature — a quantum computer that breaks P-256 does not break it.
    /// Pure ML-DSA over the canonical body with an empty context; signature 3309 bytes, SPKI public key 1974.
    /// </summary>
    /// <remarks>
    /// <para>.NET 10 implements it only where the platform's library does: OpenSSL 3.5 on Linux, current
    /// Windows. On macOS and on Linux with an older OpenSSL <c>MLDsa.IsSupported</c> is false — measured
    /// 2026-12-15 — and a verifier there reports such a record as <see cref="AgentSignatureState.KeyUnavailable"/>
    /// (not checked), never <see cref="AgentSignatureState.Invalid"/>. So an agent signs with it only when every
    /// place that must verify its records runs on such a platform.</para>
    /// </remarks>
    public const string MlDsa65 = "ml-dsa-65";

    /// <summary>
    /// Hybrid: ECDSA P-256 AND ML-DSA-65 over the same record, both of which must hold. A record keeps its
    /// standing as long as either algorithm is unbroken — the classical half against a flaw found in the young
    /// post-quantum algorithm, the post-quantum half against a quantum computer. Encoding:
    /// <see cref="HybridAgentSignature"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Valid only when both halves verify.</b> One bad half is <see cref="AgentSignatureState.Invalid"/>.
    /// Where ML-DSA is not available (macOS, Linux before OpenSSL 3.5) the classical half is still checked — a
    /// bad one is Invalid there too — but a good one is reported as
    /// <see cref="AgentSignatureState.KeyUnavailable"/>: half a hybrid signature verified is not a verified
    /// record.</para>
    /// <para>Both halves sign the record under a domain label, so neither half verifies as a plain
    /// <see cref="EcdsaP256Sha256"/> or <see cref="MlDsa65"/> signature: a half cut out of a hybrid record
    /// cannot be passed off as a single-algorithm one.</para>
    /// </remarks>
    public const string HybridEcdsaP256MlDsa65 = "ecdsa-p256+ml-dsa-65";
}
