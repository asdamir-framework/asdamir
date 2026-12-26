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

namespace Asdamir.Core.Authentication.TwoFactor;

/// <summary>
/// Recovery codes: single-use codes a person keeps for the day the phone is gone. They are shown once, when
/// they are made; what is stored is <see cref="Digest"/>, never the code.
/// </summary>
public static class RecoveryCodes
{
    /// <summary>How many codes one set holds.</summary>
    public const int Count = 10;

    // No 0/o, 1/l/i: a code is read off paper. Lower case only — a code is compared exactly as it was issued.
    private const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>A new set of <see cref="Count"/> codes of the form <c>xxxxx-xxxxx</c> (about 49 bits each).</summary>
    public static IReadOnlyList<string> Generate()
    {
        var codes = new string[Count];
        for (var i = 0; i < Count; i++)
        {
            var sb = new StringBuilder(11);
            for (var c = 0; c < 10; c++)
            {
                if (c == 5) sb.Append('-');
                sb.Append(Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]);
            }
            codes[i] = sb.ToString();
        }
        return codes;
    }

    /// <summary>
    /// What is stored in place of a code: HMAC-SHA512 (truncated to 32 bytes, 64 lower-case hex characters)
    /// over the person's id and the code, keyed with a key derived from the installation's encryption key.
    /// A reader of the table can neither read a code nor test candidates without that key.
    /// </summary>
    /// <param name="encryptionKey">The installation's <c>Security:EncryptionKey</c> (at least 32 characters).</param>
    /// <param name="userId">The person the code belongs to — the same code issued to two people has two digests.</param>
    /// <param name="code">The code as typed; only surrounding white space is removed.</param>
    /// <exception cref="InvalidOperationException">The encryption key is missing or too short.</exception>
    public static string Digest(string? encryptionKey, int userId, string code)
    {
        if (string.IsNullOrEmpty(encryptionKey) || encryptionKey.Length < 32)
            throw new InvalidOperationException(
                "Security:EncryptionKey (at least 32 characters) is required to store recovery codes safely.");

        Span<byte> key = stackalloc byte[32];
        HKDF.DeriveKey(HashAlgorithmName.SHA512, Encoding.UTF8.GetBytes(encryptionKey), key,
            salt: ReadOnlySpan<byte>.Empty, info: "asdamir:recovery-code:v1"u8);
        var message = Encoding.UTF8.GetBytes(userId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (code ?? string.Empty).Trim());
        return Convert.ToHexStringLower(HMACSHA512.HashData(key, message).AsSpan(0, 32));
    }
}
