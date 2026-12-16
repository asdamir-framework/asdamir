// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace Asdamir.Core.Contracts;

/// <summary>
/// AEAD symmetric encryption using AES-256-GCM. New ciphertexts carry a "v2:" prefix
/// so the decrypt path can distinguish them from legacy AES-CBC output and migrate
/// transparently.
///
/// Audit fix (CRITICAL):
///  - v1 used AES-CBC + PKCS7 with no MAC. Malleable; vulnerable to padding-oracle
///    attacks when error paths leak distinguishable exceptions.
///  - v1 derived the AES key as SHA256(passphrase) — a single hash round, not a KDF.
///    Low-entropy passphrases were brute-forceable.
///
/// v2 uses:
///  - AES-GCM (built-in authenticated encryption; tag detects tampering).
///  - PBKDF2-SHA256 with 200 000 iterations over a per-deployment salt to derive the
///    256-bit key. The salt comes from <c>Security:EncryptionSalt</c> when set, else
///    a deterministic SHA-256 of the passphrase (so existing deployments don't need
///    extra configuration; new deployments should set the salt for full hygiene).
///
/// Ciphertext format:
///   "v2:" + base64( nonce[12] || ciphertext || tag[16] )
///
/// Legacy ciphertexts (raw base64 of iv[16] || ciphertext, AES-CBC without integrity) are REFUSED since Core
/// 2.12.0 unless <c>Security:AllowLegacyCiphertext</c> is <c>true</c>: an unauthenticated ciphertext is
/// malleable, and no installation measured holds one. A deployment that still does turns the setting on, runs
/// <c>asdamir secrets upgrade-legacy --apply</c> until it exits 0, and turns it off.
///
/// <c>Security:EncryptionSalt</c>, when set, must be at least 16 characters. Before Core 2.12.0 a shorter one was
/// ignored silently and the key derived as if no salt were set; it now stops the service at construction.
///
/// Key derivation since Core 2.10.0: a new value is encrypted under a key from PBKDF2-SHA512 (210 000
/// iterations; salt = <c>Security:EncryptionSalt</c>, else SHA-512 of a labelled passphrase). The format and
/// the "v2:" prefix do not change — every reader that asks "is this ciphertext?" keeps its answer — and a value
/// written under the earlier PBKDF2-SHA256 key still decrypts: the SHA-512 key is tried first, and when the GCM
/// tag refuses it the SHA-256 key is tried. The tag makes that trial safe (a wrong key fails, it does not
/// produce other plaintext). A reader older than 2.10.0 cannot read a new value and FAILS rather than taking it
/// for plaintext. Both keys are derived on first use, not at construction.
/// </summary>
public class EncryptionService : IEncryptionService
{
    private const string V2Prefix = "v2:";
    private const int NonceSizeBytes = 12;       // AES-GCM standard nonce
    private const int TagSizeBytes = 16;
    private const int LegacyIvSizeBytes = 16;    // AES-CBC IV size (v1)
    private const int Pbkdf2Iterations = 200_000;
    private const int Pbkdf2Sha512Iterations = 210_000;
    private const int MinimumSaltLength = 16;

    /// <summary>The setting that re-opens the legacy AES-CBC read path (off by default since Core 2.12.0).</summary>
    public const string AllowLegacyCiphertextSetting = "Security:AllowLegacyCiphertext";

    internal const string LegacyRefusedMessage =
        "The value is not a v2 (AES-GCM) ciphertext. Values in the legacy AES-CBC form are refused since Core 2.12.0 "
        + "because they carry no integrity check. To read them once more, set " + AllowLegacyCiphertextSetting
        + "=true, run `asdamir secrets upgrade-legacy --apply` until it exits 0, then remove the setting.";

    private readonly bool _allowLegacy;

    private readonly Lazy<byte[]> _key;       // PBKDF2-SHA256 — reads values written before Core 2.10.0, and v1
    private readonly Lazy<byte[]> _keySha512; // PBKDF2-SHA512 — writes every new value

    /// <summary>
    /// Reads <c>Security:EncryptionKey</c> (and <c>Security:EncryptionSalt</c> when set) and prepares the two
    /// 256-bit AES-GCM keys derived from it — PBKDF2-SHA512 for new values, PBKDF2-SHA256 for older ones; each
    /// is derived on first use. The keys live in memory only; never log them.
    /// </summary>
    /// <param name="configuration">Application configuration supplying the <c>Security:*</c> section.</param>
    /// <exception cref="InvalidOperationException"><c>Security:EncryptionKey</c> is missing or shorter than 32
    /// characters, or <c>Security:EncryptionSalt</c> is set and shorter than 16 characters.</exception>
    public EncryptionService(IConfiguration configuration)
    {
        var encryptionKey = configuration["Security:EncryptionKey"]
            ?? throw new InvalidOperationException("Security:EncryptionKey not configured");

        if (encryptionKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Security:EncryptionKey must be at least 32 characters to derive a strong 256-bit key.");
        }

        // Salt: prefer an explicit value, fall back to a deterministic hash of the
        // passphrase so existing deployments continue to function without new config.
        var saltSource = configuration["Security:EncryptionSalt"];
        if (!string.IsNullOrWhiteSpace(saltSource) && saltSource.Length < MinimumSaltLength)
        {
            throw new InvalidOperationException(
                $"Security:EncryptionSalt is set but shorter than {MinimumSaltLength} characters. Before Core 2.12.0 such a "
                + "salt was ignored and the key derived as if none were set: remove the setting to keep exactly that key, "
                + $"or set a salt of at least {MinimumSaltLength} characters — which changes the key, so rotate the stored "
                + "values with `asdamir secrets rotate-key`.");
        }
        var explicitSalt = string.IsNullOrWhiteSpace(saltSource) ? null : Encoding.UTF8.GetBytes(saltSource);
        _allowLegacy = bool.TryParse(configuration[AllowLegacyCiphertextSetting], out var allow) && allow;
        var password = Encoding.UTF8.GetBytes(encryptionKey);

        _key = new Lazy<byte[]>(() => Rfc2898DeriveBytes.Pbkdf2(
            password,
            explicitSalt ?? SHA256.HashData(Encoding.UTF8.GetBytes("Asdamir:salt:" + encryptionKey)),
            Pbkdf2Iterations, HashAlgorithmName.SHA256, 32));
        _keySha512 = new Lazy<byte[]>(() => Rfc2898DeriveBytes.Pbkdf2(
            password,
            explicitSalt ?? SHA512.HashData(Encoding.UTF8.GetBytes("Asdamir:salt:sha512:" + encryptionKey)),
            Pbkdf2Sha512Iterations, HashAlgorithmName.SHA512, 32));
    }

    /// <inheritdoc/>
    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return plainText;

        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSizeBytes];

        using var aes = new AesGcm(_keySha512.Value, TagSizeBytes);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var output = new byte[NonceSizeBytes + cipherBytes.Length + TagSizeBytes];
        Buffer.BlockCopy(nonce, 0, output, 0, NonceSizeBytes);
        Buffer.BlockCopy(cipherBytes, 0, output, NonceSizeBytes, cipherBytes.Length);
        Buffer.BlockCopy(tag, 0, output, NonceSizeBytes + cipherBytes.Length, TagSizeBytes);

        return V2Prefix + Convert.ToBase64String(output);
    }

    /// <inheritdoc/>
    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText))
            return cipherText;

        try
        {
            if (cipherText.StartsWith(V2Prefix, StringComparison.Ordinal))
                return DecryptV2(cipherText.AsSpan(V2Prefix.Length));
            if (!_allowLegacy)
                throw new InvalidOperationException(LegacyRefusedMessage);
            return DecryptLegacyCbc(cipherText);
        }
        catch (CryptographicException ex)
        {
            // GCM auth-tag failure or CBC padding error: surface a generic exception so
            // callers can't distinguish "wrong key" from "tampered ciphertext".
            throw new InvalidOperationException("Failed to decrypt value.", ex);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Ciphertext is not valid base64.", ex);
        }
    }

    private string DecryptV2(ReadOnlySpan<char> base64Body)
    {
        var combined = Convert.FromBase64String(base64Body.ToString());
        if (combined.Length < NonceSizeBytes + TagSizeBytes)
            throw new InvalidOperationException("v2 ciphertext is too short.");

        var nonce = new byte[NonceSizeBytes];
        Buffer.BlockCopy(combined, 0, nonce, 0, NonceSizeBytes);

        var cipherLen = combined.Length - NonceSizeBytes - TagSizeBytes;
        var cipherBytes = new byte[cipherLen];
        Buffer.BlockCopy(combined, NonceSizeBytes, cipherBytes, 0, cipherLen);

        var tag = new byte[TagSizeBytes];
        Buffer.BlockCopy(combined, NonceSizeBytes + cipherLen, tag, 0, TagSizeBytes);

        var plainBytes = new byte[cipherLen];
        try
        {
            using var current = new AesGcm(_keySha512.Value, TagSizeBytes);
            current.Decrypt(nonce, cipherBytes, tag, plainBytes);
        }
        catch (AuthenticationTagMismatchException)
        {
            // Written before Core 2.10.0 (or under another key — then this fails too, and the caller sees it).
            using var earlier = new AesGcm(_key.Value, TagSizeBytes);
            earlier.Decrypt(nonce, cipherBytes, tag, plainBytes);
        }

        return Encoding.UTF8.GetString(plainBytes);
    }

    private string DecryptLegacyCbc(string cipherText)
    {
        // Backward-compat path so v1-encrypted values keep working during migration.
        // Callers should re-encrypt on next save; new values use v2 format.
        var combined = Convert.FromBase64String(cipherText);
        if (combined.Length <= LegacyIvSizeBytes)
            throw new InvalidOperationException("Legacy ciphertext is too short.");

        var iv = new byte[LegacyIvSizeBytes];
        Buffer.BlockCopy(combined, 0, iv, 0, LegacyIvSizeBytes);
        var cipherBytes = new byte[combined.Length - LegacyIvSizeBytes];
        Buffer.BlockCopy(combined, LegacyIvSizeBytes, cipherBytes, 0, cipherBytes.Length);

        using var aes = Aes.Create();
        aes.Key = _key.Value;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var decryptor = aes.CreateDecryptor();
        var plainBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
        return Encoding.UTF8.GetString(plainBytes);
    }

    /// <inheritdoc/>
    public bool IsEncrypted(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        if (text.StartsWith(V2Prefix, StringComparison.Ordinal))
            return true;

        // Only the v2 prefix marks a ciphertext: any base64 text — a token, an API key — would otherwise be
        // taken for one. The legacy guess below applies only while the legacy read path is switched on.
        if (!_allowLegacy)
            return false;

        // Legacy CBC: looks-like-base64 + at least one block of payload.
        try
        {
            var buffer = Convert.FromBase64String(text);
            return buffer.Length > LegacyIvSizeBytes;
        }
        catch
        {
            return false;
        }
    }
}
