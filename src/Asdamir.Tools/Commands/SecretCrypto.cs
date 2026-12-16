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
using System.Text;

namespace Asdamir.Tools.Commands;

/// <summary>
/// Standalone re-implementation of Core's <c>EncryptionService</c> crypto, used by the <c>secrets</c>
/// command. Kept here (instead of referencing Asdamir.Core) so the published <c>asdamir</c> dotnet tool
/// stays small — a ProjectReference to Core dragged its whole runtime graph (libphonenumber ~5 MB,
/// FluentValidation, IdentityModel/Azure, Polly, Serilog…) into the tool package, ~8 MB that stalled the
/// GitHub Packages push.
///
/// The ciphertext format is byte-for-byte Core's: v2 = <c>"v2:" + base64(nonce[12] || ciphertext ||
/// tag[16])</c> (AES-256-GCM), key = PBKDF2-SHA256(passphrase, salt, 200_000) where salt is
/// <c>Security:EncryptionSalt</c> or <c>SHA256("Asdamir:salt:" + key)</c>. Legacy v1 (AES-CBC) is still
/// decryptable for rotating old data. A cross-compat test (Tools.Tests ↔ Core.EncryptionService) pins this.
///
/// Since Tools 2.34.0 it reads a v2 value under either key Core derives — PBKDF2-SHA512 (Core 2.10.0+, tried
/// first) or PBKDF2-SHA256 — and writes with the one <see cref="KeyDerivation"/> names. The default is SHA-256:
/// the value is read by a control plane that may run an older Core, which cannot open a SHA-512 one.
/// </summary>
public sealed class SecretCrypto
{
    /// <summary>Which PBKDF2 key a v2 value is written under.</summary>
    public enum KeyDerivation
    {
        /// <summary>PBKDF2-SHA256, 200 000 iterations — readable by every Core.</summary>
        Sha256,

        /// <summary>PBKDF2-SHA512, 210 000 iterations — readable by Core 2.10.0 and later.</summary>
        Sha512,
    }

    private const string V2Prefix = "v2:";
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;
    private const int LegacyIvSizeBytes = 16;
    private const int Pbkdf2Iterations = 200_000;

    private const int Pbkdf2Sha512Iterations = 210_000;

    private readonly byte[] _key;
    private readonly byte[] _keySha512;
    private readonly KeyDerivation _write;

    public SecretCrypto(string encryptionKey, string? encryptionSalt = null, KeyDerivation write = KeyDerivation.Sha256)
    {
        if (string.IsNullOrEmpty(encryptionKey))
            throw new ArgumentException("Encryption key is required.", nameof(encryptionKey));
        if (encryptionKey.Length < 32)
            throw new ArgumentException("Encryption key must be at least 32 characters to derive a strong 256-bit key.", nameof(encryptionKey));

        // The same rule as Core 2.12.0's EncryptionService: a short salt used to be ignored silently, so a key
        // derived here could differ from what the operator meant. Refuse it, exactly as the application does.
        if (!string.IsNullOrWhiteSpace(encryptionSalt) && encryptionSalt.Length < 16)
            throw new ArgumentException(
                "The encryption salt is shorter than 16 characters. An application on Core 2.12.0+ refuses such a salt; "
                + "before that it ignored it — leave --salt empty to use the key those versions derived.", nameof(encryptionSalt));

        _write = write;
        var explicitSalt = string.IsNullOrWhiteSpace(encryptionSalt) ? null : Encoding.UTF8.GetBytes(encryptionSalt);
        var salt = explicitSalt ?? SHA256.HashData(Encoding.UTF8.GetBytes("Asdamir:salt:" + encryptionKey));
        _keySha512 = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(encryptionKey),
            explicitSalt ?? SHA512.HashData(Encoding.UTF8.GetBytes("Asdamir:salt:sha512:" + encryptionKey)),
            Pbkdf2Sha512Iterations, HashAlgorithmName.SHA512, 32);

        _key = Rfc2898DeriveBytes.Pbkdf2(
            password: Encoding.UTF8.GetBytes(encryptionKey),
            salt: salt,
            iterations: Pbkdf2Iterations,
            hashAlgorithm: HashAlgorithmName.SHA256,
            outputLength: 32);
    }

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return plainText;

        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSizeBytes];

        using var aes = new AesGcm(_write == KeyDerivation.Sha512 ? _keySha512 : _key, TagSizeBytes);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var output = new byte[NonceSizeBytes + cipherBytes.Length + TagSizeBytes];
        Buffer.BlockCopy(nonce, 0, output, 0, NonceSizeBytes);
        Buffer.BlockCopy(cipherBytes, 0, output, NonceSizeBytes, cipherBytes.Length);
        Buffer.BlockCopy(tag, 0, output, NonceSizeBytes + cipherBytes.Length, TagSizeBytes);

        return V2Prefix + Convert.ToBase64String(output);
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return cipherText;

        try
        {
            return cipherText.StartsWith(V2Prefix, StringComparison.Ordinal)
                ? DecryptV2(cipherText.AsSpan(V2Prefix.Length))
                : DecryptLegacyCbc(cipherText);
        }
        catch (CryptographicException ex)
        {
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
            using var current = new AesGcm(_keySha512, TagSizeBytes);
            current.Decrypt(nonce, cipherBytes, tag, plainBytes);
        }
        catch (AuthenticationTagMismatchException)
        {
            using var earlier = new AesGcm(_key, TagSizeBytes);
            earlier.Decrypt(nonce, cipherBytes, tag, plainBytes);
        }

        return Encoding.UTF8.GetString(plainBytes);
    }

    /// <summary>True for a v2 value this key opens only through the earlier PBKDF2-SHA256 derivation.</summary>
    /// <param name="value">A stored value.</param>
    /// <returns>False for plaintext, a legacy v1 value, a value on the SHA-512 key, or one under another key.</returns>
    public bool IsOnSha256Key(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.StartsWith(V2Prefix, StringComparison.Ordinal)) return false;
        byte[] combined;
        try { combined = Convert.FromBase64String(value[V2Prefix.Length..]); }
        catch (FormatException) { return false; }
        if (combined.Length < NonceSizeBytes + TagSizeBytes) return false;
        var nonce = combined[..NonceSizeBytes];
        var cipher = combined[NonceSizeBytes..^TagSizeBytes];
        var tag = combined[^TagSizeBytes..];
        // The GCM tag opens under exactly one key, so "opens under the SHA-256 key" already means "not the SHA-512
        // one" (a mutation adding that second check changed nothing — measured).
        try
        {
            using var g = new AesGcm(_key, TagSizeBytes);
            g.Decrypt(nonce, cipher, tag, new byte[cipher.Length]);
            return true;
        }
        catch (AuthenticationTagMismatchException) { return false; }
    }

    /// <summary>
    /// Reads a value written in the legacy v1 form (AES-CBC, no MAC) — and only one that is unambiguously
    /// that: strict base64, an IV plus whole blocks, valid padding under THIS key, and text that is valid
    /// UTF-8 with no control characters other than tab and line breaks.
    /// </summary>
    /// <param name="value">A stored value that does not start with <c>v2:</c>.</param>
    /// <param name="plainText">The decrypted text, when the result is true.</param>
    /// <returns>False for plaintext, a v2 value, or ciphertext under another key.</returns>
    /// <remarks>
    /// The strictness is the point. Without a MAC, a wrong key or a plaintext secret that happens to be
    /// base64 still "decrypts" with valid padding about once in 256 tries; the UTF-8 and control-character
    /// checks turn that garbage away, so a plaintext secret is not mistaken for ciphertext and replaced.
    /// </remarks>
    public bool TryDecryptLegacy(string value, out string plainText)
    {
        plainText = "";
        if (string.IsNullOrEmpty(value) || value.StartsWith(V2Prefix, StringComparison.Ordinal)) return false;
        byte[] combined;
        try { combined = Convert.FromBase64String(value); }
        catch (FormatException) { return false; }
        if (combined.Length <= LegacyIvSizeBytes || (combined.Length - LegacyIvSizeBytes) % 16 != 0) return false;

        byte[] plainBytes;
        try
        {
            using var aes = Aes.Create();
            aes.Key = _key;
            plainBytes = aes.DecryptCbc(combined.AsSpan(LegacyIvSizeBytes), combined.AsSpan(0, LegacyIvSizeBytes), PaddingMode.PKCS7);
        }
        catch (CryptographicException) { return false; }

        string text;
        try { text = new UTF8Encoding(false, true).GetString(plainBytes); }
        catch (DecoderFallbackException) { return false; }
        if (text.Length == 0) return false;
        foreach (var c in text)
            if (char.IsControl(c) && c is not ('\t' or '\r' or '\n')) return false;

        plainText = text;
        return true;
    }

    private string DecryptLegacyCbc(string cipherText)
    {
        var combined = Convert.FromBase64String(cipherText);
        if (combined.Length <= LegacyIvSizeBytes)
            throw new InvalidOperationException("Legacy ciphertext is too short.");

        var iv = new byte[LegacyIvSizeBytes];
        Buffer.BlockCopy(combined, 0, iv, 0, LegacyIvSizeBytes);
        var cipherBytes = new byte[combined.Length - LegacyIvSizeBytes];
        Buffer.BlockCopy(combined, LegacyIvSizeBytes, cipherBytes, 0, cipherBytes.Length);

        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var decryptor = aes.CreateDecryptor();
        var plainBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
