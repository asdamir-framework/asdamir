// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Globalization;
using System.Text;

namespace Asdamir.Core.Authentication.TwoFactor;

/// <summary>
/// A QR code encoder (ISO/IEC 18004, byte mode, error-correction level M, versions 1–13: up to 331 bytes) —
/// enough for an authenticator app's provisioning address, with no library and no network.
/// </summary>
public sealed class QrCode
{
    // Per version (index = version): error-correction codewords per block, blocks in group 1, data codewords
    // per block in group 1, blocks in group 2 (each one codeword longer). Level M, ISO/IEC 18004 table 9.
    private static readonly (int Ec, int G1, int D1, int G2)[] Blocks =
    [
        (0, 0, 0, 0),
        (10, 1, 16, 0), (16, 1, 28, 0), (26, 1, 44, 0), (18, 2, 32, 0), (24, 2, 43, 0),
        (16, 4, 27, 0), (18, 4, 31, 0), (22, 2, 38, 2), (22, 3, 36, 2), (26, 4, 43, 1),
        (30, 1, 50, 4), (22, 6, 36, 2), (22, 8, 37, 1),
    ];

    private static readonly int[][] Alignment =
    [
        [], [], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46],
        [6, 28, 50], [6, 30, 54], [6, 32, 58], [6, 34, 62],
    ];

    private readonly bool[,] _modules;
    private readonly bool[,] _function;

    /// <summary>Modules per side.</summary>
    public int Size { get; }

    /// <summary>The symbol's version (1–13).</summary>
    public int Version { get; }

    private QrCode(int version)
    {
        Version = version;
        Size = 17 + 4 * version;
        _modules = new bool[Size, Size];
        _function = new bool[Size, Size];
    }

    /// <summary>True when the module at column <paramref name="x"/>, row <paramref name="y"/> is dark.</summary>
    public bool this[int x, int y] => _modules[y, x];

    /// <summary>Encodes a text (as UTF-8 bytes).</summary>
    /// <exception cref="ArgumentException">The text is longer than 331 bytes.</exception>
    public static QrCode Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var data = Encoding.UTF8.GetBytes(text);

        var version = 0;
        for (var v = 1; v < Blocks.Length; v++)
        {
            if (4 + (v <= 9 ? 8 : 16) + data.Length * 8 <= DataCodewords(v) * 8) { version = v; break; }
        }
        if (version == 0) throw new ArgumentException("The text is too long for a QR code of this encoder (331 bytes).", nameof(text));

        // Mode indicator (byte), character count, the bytes, terminator, padding.
        var capacityBits = DataCodewords(version) * 8;
        var bits = new List<bool>(capacityBits);
        Append(bits, 0b0100, 4);
        Append(bits, data.Length, version <= 9 ? 8 : 16);
        foreach (var b in data) Append(bits, b, 8);
        Append(bits, 0, Math.Min(4, capacityBits - bits.Count));
        Append(bits, 0, (8 - bits.Count % 8) % 8);
        for (var pad = 0xEC; bits.Count < capacityBits; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);

        var codewords = new byte[bits.Count / 8];
        for (var i = 0; i < bits.Count; i++)
            if (bits[i]) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

        var qr = new QrCode(version);
        qr.DrawFunctionPatterns();
        qr.DrawCodewords(Interleave(version, codewords));

        var best = 0;
        var bestPenalty = int.MaxValue;
        for (var mask = 0; mask < 8; mask++)
        {
            qr.ApplyMask(mask);
            qr.DrawFormat(mask);
            var penalty = qr.Penalty();
            if (penalty < bestPenalty) { bestPenalty = penalty; best = mask; }
            qr.ApplyMask(mask); // XOR again: undone
        }
        qr.ApplyMask(best);
        qr.DrawFormat(best);
        return qr;
    }

    /// <summary>
    /// The symbol as an SVG element (dark modules as one path, a four-module quiet zone, no styling of its
    /// own beyond black on white — a QR code must stay black on white under any theme to be readable).
    /// </summary>
    /// <param name="title">The accessible name of the image.</param>
    public string ToSvg(string title)
    {
        const int quiet = 4;
        var side = Size + quiet * 2;
        var sb = new StringBuilder(Size * Size * 8);
        sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {side} {side}\" role=\"img\" shape-rendering=\"crispEdges\">");
        sb.Append("<title>").Append(System.Net.WebUtility.HtmlEncode(title)).Append("</title>");
        sb.Append(CultureInfo.InvariantCulture, $"<rect width=\"{side}\" height=\"{side}\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                if (_modules[y, x]) sb.Append(CultureInfo.InvariantCulture, $"M{x + quiet} {y + quiet}h1v1h-1z");
        sb.Append("\"/></svg>");
        return sb.ToString();
    }

    private static int DataCodewords(int version)
    {
        var (_, g1, d1, g2) = Blocks[version];
        return g1 * d1 + g2 * (d1 + 1);
    }

    private static void Append(List<bool> bits, int value, int count)
    {
        for (var i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
    }

    private static byte[] Interleave(int version, byte[] data)
    {
        var (ec, g1, d1, g2) = Blocks[version];
        var generator = Generator(ec);
        var blocks = new List<(byte[] Data, byte[] Ec)>();
        var offset = 0;
        for (var b = 0; b < g1 + g2; b++)
        {
            var length = b < g1 ? d1 : d1 + 1;
            var block = data.AsSpan(offset, length).ToArray();
            offset += length;
            blocks.Add((block, Remainder(block, generator)));
        }

        var result = new List<byte>(data.Length + ec * blocks.Count);
        for (var i = 0; i <= d1; i++)
            foreach (var (block, _) in blocks)
                if (i < block.Length) result.Add(block[i]);
        for (var i = 0; i < ec; i++)
            foreach (var (_, check) in blocks) result.Add(check[i]);
        return [.. result];
    }

    // Reed–Solomon over GF(2^8) with the QR polynomial x^8 + x^4 + x^3 + x^2 + 1 (0x11D).
    private static byte Multiply(byte a, byte b)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((b >> i) & 1) * a;
        }
        return (byte)z;
    }

    private static byte[] Generator(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        byte root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = Multiply(root, 0x02);
        }
        return result;
    }

    private static byte[] Remainder(byte[] data, byte[] generator)
    {
        var result = new byte[generator.Length];
        foreach (var b in data)
        {
            var factor = (byte)(b ^ result[0]);
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (var i = 0; i < result.Length; i++) result[i] ^= Multiply(generator[i], factor);
        }
        return result;
    }

    private void SetFunction(int x, int y, bool dark)
    {
        _modules[y, x] = dark;
        _function[y, x] = true;
    }

    private void DrawFunctionPatterns()
    {
        for (var i = 0; i < Size; i++)
        {
            SetFunction(6, i, i % 2 == 0);
            SetFunction(i, 6, i % 2 == 0);
        }

        DrawFinder(3, 3);
        DrawFinder(Size - 4, 3);
        DrawFinder(3, Size - 4);

        var positions = Alignment[Version];
        for (var i = 0; i < positions.Length; i++)
            for (var j = 0; j < positions.Length; j++)
            {
                // Not where the three finder patterns are.
                if ((i == 0 && j == 0) || (i == 0 && j == positions.Length - 1) || (i == positions.Length - 1 && j == 0)) continue;
                for (var dy = -2; dy <= 2; dy++)
                    for (var dx = -2; dx <= 2; dx++)
                        SetFunction(positions[i] + dx, positions[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

        DrawFormat(0); // reserves the format modules; the real bits are drawn per mask
        DrawVersion();
    }

    private void DrawFinder(int cx, int cy)
    {
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int x = cx + dx, y = cy + dy;
                if (x >= 0 && x < Size && y >= 0 && y < Size) SetFunction(x, y, distance != 2 && distance != 4);
            }
    }

    private void DrawFormat(int mask)
    {
        // Level M is 00; BCH(15,5) with generator 0x537, masked with 0x5412.
        var data = mask;
        var rem = data;
        for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        var bits = ((data << 10) | rem) ^ 0x5412;

        for (var i = 0; i <= 5; i++) SetFunction(8, i, Bit(bits, i));
        SetFunction(8, 7, Bit(bits, 6));
        SetFunction(8, 8, Bit(bits, 7));
        SetFunction(7, 8, Bit(bits, 8));
        for (var i = 9; i < 15; i++) SetFunction(14 - i, 8, Bit(bits, i));

        for (var i = 0; i < 8; i++) SetFunction(Size - 1 - i, 8, Bit(bits, i));
        for (var i = 8; i < 15; i++) SetFunction(8, Size - 15 + i, Bit(bits, i));
        SetFunction(8, Size - 8, true);
    }

    private void DrawVersion()
    {
        if (Version < 7) return;
        var rem = Version;
        for (var i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        var bits = (Version << 12) | rem;
        for (var i = 0; i < 18; i++)
        {
            int a = Size - 11 + i % 3, b = i / 3;
            SetFunction(a, b, Bit(bits, i));
            SetFunction(b, a, Bit(bits, i));
        }
    }

    private void DrawCodewords(byte[] data)
    {
        var i = 0;
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < Size; vert++)
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? Size - 1 - vert : vert;
                    if (_function[y, x] || i >= data.Length * 8) continue;
                    _modules[y, x] = Bit(data[i >> 3], 7 - (i & 7));
                    i++;
                }
        }
    }

    private void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                if (_function[y, x]) continue;
                var invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                };
                if (invert) _modules[y, x] = !_modules[y, x];
            }
    }

    // The four penalty rules of the standard; the mask with the lowest sum is the easiest to read.
    private int Penalty()
    {
        var result = 0;
        for (var pass = 0; pass < 2; pass++)
            for (var a = 0; a < Size; a++)
            {
                var run = 0;
                var colour = false;
                var history = 0;
                for (var b = 0; b < Size; b++)
                {
                    var dark = pass == 0 ? _modules[a, b] : _modules[b, a];
                    if (b > 0 && dark == colour) { run++; if (run == 5) result += 3; else if (run > 5) result++; }
                    else { colour = dark; run = 1; }
                    history = ((history << 1) | (dark ? 1 : 0)) & 0x7FF;
                    if (b >= 10 && (history == 0b10111010000 || history == 0b00001011101)) result += 40;
                }
            }

        for (var y = 0; y < Size - 1; y++)
            for (var x = 0; x < Size - 1; x++)
            {
                var c = _modules[y, x];
                if (c == _modules[y, x + 1] && c == _modules[y + 1, x] && c == _modules[y + 1, x + 1]) result += 3;
            }

        var darkCount = 0;
        foreach (var m in _modules) if (m) darkCount++;
        var total = Size * Size;
        result += (Math.Abs(darkCount * 20 - total * 10) + total - 1) / total * 10 - 10 < 0
            ? 0
            : ((Math.Abs(darkCount * 20 - total * 10) + total - 1) / total - 1) * 10;
        return result;
    }

    private static bool Bit(int value, int index) => ((value >> index) & 1) != 0;
}
