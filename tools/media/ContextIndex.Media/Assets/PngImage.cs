// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Buffers.Binary;
using System.IO.Compression;

namespace ContextIndex.Media.Assets;

/// <summary>
/// A minimal PNG codec (8-bit RGB and RGBA, grey and grey with alpha, not interlaced) for pixel comparisons of PNG assets and for test
/// images. WebP images are compared by the generator's browser (<c>--compare-with</c> of the showcase), which decodes them.
/// </summary>
public sealed class PngImage(int width, int height, byte[] rgba)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    /// <summary>Pixels as RGBA, row by row.</summary>
    public byte[] Rgba { get; } = rgba;

    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static PngImage Decode(byte[] png)
    {
        if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Signature)) throw new InvalidDataException("not a PNG");
        int width = 0, height = 0, colorType = 0, bitDepth = 0;
        using var idat = new MemoryStream();
        var offset = 8;
        while (offset + 8 <= png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            var data = png.AsSpan(offset + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                bitDepth = data[8];
                colorType = data[9];
                if (data[12] != 0) throw new NotSupportedException("interlaced PNG");
            }
            else if (type == "IDAT") idat.Write(data);
            else if (type == "IEND") break;
            offset += 12 + length;
        }
        if (bitDepth != 8) throw new NotSupportedException($"PNG bit depth {bitDepth}");
        var channels = colorType switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new NotSupportedException($"PNG colour type {colorType}") };
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        var stride = width * channels;
        var previous = new byte[stride];
        var current = new byte[stride];
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var filter = bytes[y * (stride + 1)];
            Array.Copy(bytes, y * (stride + 1) + 1, current, 0, stride);
            for (var x = 0; x < stride; x++)
            {
                int a = x >= channels ? current[x - channels] : 0, b = previous[x], c = x >= channels ? previous[x - channels] : 0;
                current[x] = (byte)(current[x] + filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException("PNG filter " + filter),
                });
            }
            for (var x = 0; x < width; x++)
            {
                var o = (y * width + x) * 4;
                var i = x * channels;
                switch (channels)
                {
                    case 1: rgba[o] = rgba[o + 1] = rgba[o + 2] = current[i]; rgba[o + 3] = 255; break;
                    case 2: rgba[o] = rgba[o + 1] = rgba[o + 2] = current[i]; rgba[o + 3] = current[i + 1]; break;
                    case 3: rgba[o] = current[i]; rgba[o + 1] = current[i + 1]; rgba[o + 2] = current[i + 2]; rgba[o + 3] = 255; break;
                    default: Array.Copy(current, i, rgba, o, 4); break;
                }
            }
            (previous, current) = (current, previous);
        }
        return new PngImage(width, height, rgba);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>Encodes as an 8-bit RGBA PNG (filter 0).</summary>
    public byte[] Encode()
    {
        using var output = new MemoryStream();
        output.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8;
        header[9] = 6;
        Chunk(output, "IHDR", header);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
            for (var y = 0; y < Height; y++)
            {
                z.WriteByte(0);
                z.Write(Rgba, y * Width * 4, Width * 4);
            }
        Chunk(output, "IDAT", raw.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    private static void Chunk(Stream output, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        var crc = Crc32([.. typeBytes, .. data]);
        Span<byte> c = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(c, crc);
        output.Write(c);
    }
}

/// <summary>The result of comparing two images pixel by pixel.</summary>
public sealed record ImageDifference(bool SameSize, long DifferentPixels, long Pixels)
{
    public double Ratio => Pixels == 0 ? 1 : (double)DifferentPixels / Pixels;

    /// <summary>No meaningful visual change: same size and at most <paramref name="maxRatio"/> of the pixels differ beyond the tolerance.</summary>
    public bool Same(double maxRatio) => SameSize && Ratio <= maxRatio;

    public static ImageDifference Compare(PngImage a, PngImage b, int tolerance)
    {
        if (a.Width != b.Width || a.Height != b.Height) return new(false, Math.Max((long)a.Width * a.Height, (long)b.Width * b.Height), Math.Max((long)a.Width * a.Height, (long)b.Width * b.Height));
        long different = 0;
        for (var i = 0; i < a.Rgba.Length; i += 4)
            if (Math.Abs(a.Rgba[i] - b.Rgba[i]) > tolerance || Math.Abs(a.Rgba[i + 1] - b.Rgba[i + 1]) > tolerance
                || Math.Abs(a.Rgba[i + 2] - b.Rgba[i + 2]) > tolerance || Math.Abs(a.Rgba[i + 3] - b.Rgba[i + 3]) > tolerance)
                different++;
        return new(true, different, (long)a.Width * a.Height);
    }
}
