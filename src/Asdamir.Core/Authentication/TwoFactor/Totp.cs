// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Asdamir.Core.Authentication.TwoFactor;

/// <summary>
/// Time-based one-time passwords as authenticator apps compute them (RFC 6238 over RFC 4226): a shared
/// 160-bit secret, 30-second time steps, six digits.
/// <para>The MAC is HMAC-SHA1 because that is the one variant every authenticator app in the field
/// implements; the weakness of SHA-1 is collisions, which an HMAC does not depend on. This file is the only
/// place in the framework where SHA-1 appears, and the cryptography inventory gate names it.</para>
/// </summary>
public static class Totp
{
    /// <summary>Seconds in one time step.</summary>
    public const int PeriodSeconds = 30;

    /// <summary>Digits in a code.</summary>
    public const int Digits = 6;

    /// <summary>Time steps accepted on each side of the current one (clock difference between phone and server).</summary>
    public const int WindowSteps = 1;

    /// <summary>The name an authenticator app shows when the installation sets none.</summary>
    public const string DefaultIssuer = "Asdamir";

    /// <summary>The installation setting that names the issuer (<c>AppConfigurations</c>, console scope).</summary>
    public const string IssuerKey = "TwoFactor:Issuer";

    /// <summary>A new shared secret: 160 bits from the system's random generator, as 32 base32 characters.</summary>
    public static string GenerateSecret()
    {
        Span<byte> bytes = stackalloc byte[20];
        RandomNumberGenerator.Fill(bytes);
        return Base32.Encode(bytes);
    }

    /// <summary>
    /// The <c>otpauth://</c> address an authenticator app reads from a QR code:
    /// <c>otpauth://totp/Issuer:account?secret=…&amp;issuer=Issuer&amp;algorithm=SHA1&amp;digits=6&amp;period=30</c>.
    /// </summary>
    /// <param name="issuer">The name the app shows for the entry; empty means <see cref="DefaultIssuer"/>.</param>
    /// <param name="account">The person's e-mail.</param>
    /// <param name="secret">The base32 secret.</param>
    public static string ProvisioningUri(string? issuer, string account, string secret)
    {
        var name = string.IsNullOrWhiteSpace(issuer) ? DefaultIssuer : issuer.Trim().Replace(":", " ", StringComparison.Ordinal);
        return "otpauth://totp/" + Uri.EscapeDataString(name) + ":" + Uri.EscapeDataString(account)
             + "?secret=" + secret
             + "&issuer=" + Uri.EscapeDataString(name)
             + "&algorithm=SHA1&digits=" + Digits.ToString(CultureInfo.InvariantCulture)
             + "&period=" + PeriodSeconds.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The time step a moment falls in (seconds since 1970 divided by the period).</summary>
    public static long StepOf(DateTimeOffset moment) => moment.ToUnixTimeSeconds() / PeriodSeconds;

    /// <summary>The code of one time step.</summary>
    /// <param name="secret">The base32 secret.</param>
    /// <param name="step">The time step.</param>
    /// <param name="digits">Digits in the code (6 everywhere in the framework; 8 only for the RFC's test vectors).</param>
    /// <exception cref="FormatException">The secret is not base32.</exception>
    public static string Compute(string secret, long step, int digits = Digits) => Compute(Base32.Decode(secret), step, digits);

    private static string Compute(ReadOnlySpan<byte> key, long step, int digits)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> mac = stackalloc byte[20];
        HMACSHA1.HashData(key, counter, mac);

        var offset = mac[19] & 0x0F;
        var binary = ((mac[offset] & 0x7F) << 24) | (mac[offset + 1] << 16) | (mac[offset + 2] << 8) | mac[offset + 3];
        var modulus = 1;
        for (var i = 0; i < digits; i++) modulus *= 10;
        return (binary % modulus).ToString(new string('0', digits), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Checks a code a person typed. A code is accepted when it is the code of the current time step or of
    /// one step on either side, AND that step is later than <paramref name="lastAcceptedStep"/> — so a code
    /// that was already used (or an older one) is refused however soon it is presented again.
    /// </summary>
    /// <param name="secret">The base32 secret.</param>
    /// <param name="code">What was typed; anything but exactly six digits is refused.</param>
    /// <param name="now">The server's time.</param>
    /// <param name="lastAcceptedStep">The step of the last accepted code of this enrolment; <c>null</c> when none was.</param>
    /// <param name="matchedStep">The step whose code matched. The caller stores it as the new last accepted
    /// step in the same statement that accepts the sign-in.</param>
    /// <returns><c>true</c> when the code is accepted.</returns>
    public static bool Verify(string secret, string? code, DateTimeOffset now, long? lastAcceptedStep, out long matchedStep)
    {
        matchedStep = 0;
        if (code is null) return false;
        var typed = code.Trim();
        if (typed.Length != Digits) return false;
        foreach (var c in typed) if (c is < '0' or > '9') return false;

        byte[] key;
        try { key = Base32.Decode(secret); }
        catch (FormatException) { return false; }

        Span<byte> typedBytes = stackalloc byte[Digits];
        Encoding.ASCII.GetBytes(typed, typedBytes);
        Span<byte> candidate = stackalloc byte[Digits];

        // Every candidate is computed and compared in constant time, with no early exit: how long the check
        // takes says nothing about which step matched or how many digits were right.
        var current = StepOf(now);
        var found = false;
        long hit = 0;
        for (var step = current - WindowSteps; step <= current + WindowSteps; step++)
        {
            Encoding.ASCII.GetBytes(Compute(key, step, Digits), candidate);
            var equal = CryptographicOperations.FixedTimeEquals(candidate, typedBytes);
            var fresh = lastAcceptedStep is not { } last || step > last;
            if (equal && fresh && !found)
            {
                found = true;
                hit = step;
            }
        }
        matchedStep = hit;
        return found;
    }
}

/// <summary>Base32 (RFC 4648, upper case, no padding) — the form authenticator apps take a secret in.</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Encodes bytes as base32 without padding.</summary>
    public static string Encode(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>Decodes base32; spaces, hyphens, padding and letter case are ignored.</summary>
    /// <exception cref="FormatException">A character outside the base32 alphabet.</exception>
    public static byte[] Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var output = new List<byte>(text.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var raw in text)
        {
            if (raw is ' ' or '-' or '=') continue;
            var index = Alphabet.IndexOf(char.ToUpperInvariant(raw), StringComparison.Ordinal);
            if (index < 0) throw new FormatException("Not a base32 character.");
            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
            buffer &= 0xFFFF;
        }
        return [.. output];
    }
}
