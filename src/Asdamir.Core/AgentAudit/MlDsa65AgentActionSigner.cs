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
/// Signs with ML-DSA-65 — see <see cref="AgentSignatureAlgorithms.MlDsa65"/>. The post-quantum counterpart of
/// <see cref="EcdsaP256AgentActionSigner"/>; same contract, same canonical body.
/// </summary>
public sealed class MlDsa65AgentActionSigner : IAgentActionSigner, IDisposable
{
    private readonly MLDsa _key;
    private readonly string _keyId;

    /// <summary>Creates a signer over a key the caller owns.</summary>
    /// <param name="keyId">The registered key id, recorded on every signature this signer produces.</param>
    /// <param name="key">An ML-DSA-65 private key. This instance takes ownership and disposes it.</param>
    /// <exception cref="ArgumentException">The key is not an ML-DSA-65 key.</exception>
    public MlDsa65AgentActionSigner(string keyId, MLDsa key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentNullException.ThrowIfNull(key);
        if (key.Algorithm != MLDsaAlgorithm.MLDsa65)
            throw new ArgumentException($"The key is {key.Algorithm.Name}; this signer writes {AgentSignatureAlgorithms.MlDsa65}.", nameof(key));
        _keyId = keyId;
        _key = key;
    }

    /// <summary>Creates a signer from the 32-byte private seed of FIPS 204 (ξ) — the key's canonical private form.</summary>
    /// <param name="keyId">The registered key id.</param>
    /// <param name="privateSeed">The 32-byte seed (<c>MLDsa.ExportMLDsaPrivateSeed()</c>).</param>
    /// <returns>A signer that owns the imported key.</returns>
    /// <exception cref="PlatformNotSupportedException">This platform has no ML-DSA (<c>MLDsa.IsSupported</c> is false).</exception>
    /// <remarks>
    /// <para>The seed, not PKCS#8: in .NET 10 the PKCS#8 import of ML-DSA is marked for evaluation (SYSLIB5006),
    /// and PKCS#8 has three encodings of this key. The seed has one.</para>
    /// <para>The caller owns the seed's handling exactly as for <see cref="EcdsaP256AgentActionSigner.FromPkcs8"/>:
    /// the framework neither logs, stores nor transmits it.</para>
    /// </remarks>
    public static MlDsa65AgentActionSigner FromPrivateSeed(string keyId, ReadOnlySpan<byte> privateSeed)
    {
        if (!MLDsa.IsSupported)
            throw new PlatformNotSupportedException("ML-DSA is not available on this platform (it needs OpenSSL 3.5 on Linux, or a current Windows).");
        var key = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa65, privateSeed);
        try
        {
            return new MlDsa65AgentActionSigner(keyId, key);
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public AgentActionSignature Sign(ReadOnlySpan<byte> canonicalPrefix)
    {
        var value = new byte[MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes];
        _key.SignData(canonicalPrefix, value);
        return new AgentActionSignature(AgentSignatureAlgorithms.MlDsa65, _keyId, value);
    }

    /// <summary>Disposes the private key.</summary>
    public void Dispose() => _key.Dispose();
}
