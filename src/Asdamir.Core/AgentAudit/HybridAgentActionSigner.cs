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
/// Signs with ECDSA P-256 and ML-DSA-65 together — see <see cref="AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65"/>.
/// One key id names the pair; the registered public key is <see cref="HybridAgentSignature.EncodePublicKey"/>.
/// </summary>
public sealed class HybridAgentActionSigner : IAgentActionSigner, IDisposable
{
    private const string P256Oid = "1.2.840.10045.3.1.7";

    private readonly string _keyId;
    private readonly ECDsa _ecdsa;
    private readonly MLDsa _mlDsa;

    /// <summary>Creates a signer over two keys the caller owns.</summary>
    /// <param name="keyId">The registered key id, recorded on every signature.</param>
    /// <param name="ecdsa">A P-256 private key. This instance takes ownership and disposes it.</param>
    /// <param name="mlDsa">An ML-DSA-65 private key. This instance takes ownership and disposes it.</param>
    /// <exception cref="ArgumentException">A key is not of the expected kind.</exception>
    public HybridAgentActionSigner(string keyId, ECDsa ecdsa, MLDsa mlDsa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentNullException.ThrowIfNull(ecdsa);
        ArgumentNullException.ThrowIfNull(mlDsa);
        if (ecdsa.ExportParameters(false).Curve.Oid?.Value != P256Oid)
            throw new ArgumentException("The ECDSA key is not a P-256 key.", nameof(ecdsa));
        if (mlDsa.Algorithm != MLDsaAlgorithm.MLDsa65)
            throw new ArgumentException($"The post-quantum key is {mlDsa.Algorithm.Name}; this signer writes ML-DSA-65.", nameof(mlDsa));
        _keyId = keyId;
        _ecdsa = ecdsa;
        _mlDsa = mlDsa;
    }

    /// <summary>Creates a signer from the two private keys' canonical forms.</summary>
    /// <param name="keyId">The registered key id.</param>
    /// <param name="ecdsaPkcs8">The P-256 private key, unencrypted PKCS#8 DER.</param>
    /// <param name="mlDsaPrivateSeed">The 32-byte ML-DSA-65 seed (<c>MLDsa.ExportMLDsaPrivateSeed()</c>).</param>
    /// <returns>A signer that owns both imported keys.</returns>
    /// <exception cref="PlatformNotSupportedException">This platform has no ML-DSA.</exception>
    /// <remarks>The caller owns both secrets' handling, as for <see cref="EcdsaP256AgentActionSigner.FromPkcs8"/>.</remarks>
    public static HybridAgentActionSigner FromPrivateKeys(string keyId, ReadOnlySpan<byte> ecdsaPkcs8, ReadOnlySpan<byte> mlDsaPrivateSeed)
    {
        if (!MLDsa.IsSupported)
            throw new PlatformNotSupportedException("ML-DSA is not available on this platform (it needs OpenSSL 3.5 on Linux, or a current Windows).");
        var ecdsa = ECDsa.Create();
        MLDsa? mlDsa = null;
        try
        {
            ecdsa.ImportPkcs8PrivateKey(ecdsaPkcs8, out _);
            mlDsa = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa65, mlDsaPrivateSeed);
            return new HybridAgentActionSigner(keyId, ecdsa, mlDsa);
        }
        catch
        {
            ecdsa.Dispose();
            mlDsa?.Dispose();
            throw;
        }
    }

    /// <summary>The public key to register for this signer's key id.</summary>
    /// <returns><see cref="HybridAgentSignature.EncodePublicKey"/> of the two public halves.</returns>
    public byte[] ExportPublicKey()
        => HybridAgentSignature.EncodePublicKey(_ecdsa.ExportSubjectPublicKeyInfo(), _mlDsa.ExportMLDsaPublicKey());

    /// <inheritdoc />
    public AgentActionSignature Sign(ReadOnlySpan<byte> canonicalPrefix)
    {
        var ecdsa = _ecdsa.SignData(
            HybridAgentSignature.EcdsaMessage(canonicalPrefix),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var mlDsa = new byte[MLDsaAlgorithm.MLDsa65.SignatureSizeInBytes];
        _mlDsa.SignData(canonicalPrefix, mlDsa, HybridAgentSignature.LabelBytes);
        return new AgentActionSignature(
            AgentSignatureAlgorithms.HybridEcdsaP256MlDsa65, _keyId, HybridAgentSignature.EncodeSignature(ecdsa, mlDsa));
    }

    /// <summary>Disposes both private keys.</summary>
    public void Dispose()
    {
        _ecdsa.Dispose();
        _mlDsa.Dispose();
    }
}
