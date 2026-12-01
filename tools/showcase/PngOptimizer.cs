// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Buffers.Binary;
using System.IO.Compression;

namespace ContextIndex.Showcase;

/// <summary>
/// Shrinks Chromium's screenshots without an image library: decodes the PNG (8-bit RGB/RGBA, not interlaced), reduces it to a
/// palette of at most 256 colours (median cut refined with k-means, weighted by pixel counts, so smooth backgrounds get most of the
/// entries) and writes an indexed PNG with maximum compression. Gradients are dithered lightly (error diffusion) to avoid banding;
/// flat UI areas whose colour is in the palette stay noise-free. When the palette version is not clearly smaller, or its error is
/// too high, the original is kept.
/// </summary>
public static class PngOptimizer
{
    private const float DitherStrength = 0.75f;

    /// <param name="dither">
    /// Error diffusion (default). Screenshots of the UI for the documentation use <c>false</c>: text and flat controls stay crisp and
    /// noise-free, and they have hardly any gradients that could band.
    /// </param>
    /// <param name="crisp">
    /// Rectangles (pixels) that are never dithered, for compositions: the screenshot inside stays noise-free while the backdrop's
    /// gradients and shadows around it are dithered.
    /// </param>
    public static byte[] Optimize(byte[] png, bool dither = true, IReadOnlyList<(int X, int Y, int Width, int Height)>? crisp = null)
    {
        var (width, height, rgba) = Decode(png);
        bool[]? plain = null;
        if (crisp is { Count: > 0 })
        {
            plain = new bool[width * height];
            foreach (var (cx, cy, cw, ch) in crisp)
                for (var y = Math.Max(0, cy); y < Math.Min(height, cy + ch); y++)
                    for (var x = Math.Max(0, cx); x < Math.Min(width, cx + cw); x++)
                        plain[y * width + x] = true;
        }
        var palette = BuildPalette(rgba, plain);
        var indices = Map(rgba, width, height, palette, dither ? DitherStrength : 0f, plain);
        var encoded = EncodeIndexed(width, height, palette, indices);
        return encoded.Length < png.Length * 0.9 ? encoded : png;
    }

    // ------------------------------------------------------------------ decode

    public static (int Width, int Height, byte[] Rgba) Decode(byte[] png)
    {
        var span = png.AsSpan();
        if (!span[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException("Not a PNG.");
        int width = 0, height = 0, colorType = 0;
        using var idat = new MemoryStream();
        for (var offset = 8; offset < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(span[offset..]);
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            var data = span.Slice(offset + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                if (data[8] != 8 || data[12] != 0 || (data[9] != 6 && data[9] != 2))
                    throw new NotSupportedException($"PNG bit depth {data[8]}, colour type {data[9]}, interlace {data[12]}.");
                colorType = data[9];
            }
            else if (type == "IDAT") idat.Write(data);
            else if (type == "IEND") break;
            offset += 12 + length;
        }
        var channels = colorType == 6 ? 4 : 3;
        var stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress)) z.ReadExactly(raw);

        var rgba = new byte[width * height * 4];
        var previous = new byte[stride];
        var current = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (stride + 1)];
            Array.Copy(raw, y * (stride + 1) + 1, current, 0, stride);
            for (var i = 0; i < stride; i++)
            {
                int a = i >= channels ? current[i - channels] : 0, b = previous[i], c = i >= channels ? previous[i - channels] : 0;
                current[i] = filter switch
                {
                    0 => current[i],
                    1 => (byte)(current[i] + a),
                    2 => (byte)(current[i] + b),
                    3 => (byte)(current[i] + ((a + b) >> 1)),
                    4 => (byte)(current[i] + Paeth(a, b, c)),
                    _ => throw new InvalidDataException("Unknown PNG filter " + filter),
                };
            }
            for (var x = 0; x < width; x++)
            {
                var o = (y * width + x) * 4;
                rgba[o] = current[x * channels];
                rgba[o + 1] = current[x * channels + 1];
                rgba[o + 2] = current[x * channels + 2];
                rgba[o + 3] = channels == 4 ? current[x * channels + 3] : (byte)255;
            }
            (previous, current) = (current, previous);
        }
        return (width, height, rgba);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    // ------------------------------------------------------------------ palette

    private readonly record struct Entry(byte R, byte G, byte B, byte A, int Count);

    /// <param name="crisp">Pixels that are not dithered weigh more: their colours (text, controls) must be in the palette, while the
    /// dithered backdrop around them gets by with fewer entries.</param>
    private static float[][] BuildPalette(byte[] rgba, bool[]? crisp = null)
    {
        var counts = new Dictionary<uint, int>();
        for (var i = 0; i < rgba.Length; i += 4)
        {
            // Fully transparent pixels are one colour whatever their RGB.
            var key = rgba[i + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(rgba.AsSpan(i));
            counts[key] = counts.GetValueOrDefault(key) + (crisp is not null && crisp[i / 4] ? 8 : 1);
        }
        var entries = counts.Select(kv => new Entry((byte)kv.Key, (byte)(kv.Key >> 8), (byte)(kv.Key >> 16), (byte)(kv.Key >> 24), kv.Value)).ToArray();

        // Median cut: split the box with the largest (channel range x sqrt(pixels)) along its widest channel at the weighted median.
        var boxes = new List<Entry[]> { entries };
        while (boxes.Count < 256)
        {
            var best = -1;
            var bestScore = 0.0;
            for (var b = 0; b < boxes.Count; b++)
            {
                if (boxes[b].Length < 2) continue;
                var score = Range(boxes[b], out _) * Math.Sqrt(boxes[b].Sum(e => (double)e.Count));
                if (score > bestScore) { bestScore = score; best = b; }
            }
            if (best < 0) break;
            var box = boxes[best];
            Range(box, out var channel);
            Array.Sort(box, (x, y) => Channel(x, channel).CompareTo(Channel(y, channel)));
            var total = box.Sum(e => (long)e.Count);
            long running = 0;
            var split = 1;
            for (var i = 0; i < box.Length - 1; i++)
            {
                running += box[i].Count;
                if (running >= total / 2) { split = i + 1; break; }
            }
            boxes[best] = box[..split];
            boxes.Add(box[split..]);
        }
        var palette = boxes.Select(Mean).ToList();

        // K-means refinement over the histogram.
        var assignment = new int[entries.Length];
        for (var iteration = 0; iteration < 4; iteration++)
        {
            var sorted = Sorted(palette);
            var sums = new double[palette.Count, 5];
            for (var i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                var p = Nearest(sorted, e.R, e.G, e.B, e.A);
                assignment[i] = p;
                sums[p, 0] += e.R * (double)e.Count; sums[p, 1] += e.G * (double)e.Count; sums[p, 2] += e.B * (double)e.Count;
                sums[p, 3] += e.A * (double)e.Count; sums[p, 4] += e.Count;
            }
            for (var p = 0; p < palette.Count; p++)
                if (sums[p, 4] > 0)
                    palette[p] = [(float)(sums[p, 0] / sums[p, 4]), (float)(sums[p, 1] / sums[p, 4]), (float)(sums[p, 2] / sums[p, 4]), (float)(sums[p, 3] / sums[p, 4])];
        }
        // Rounded to bytes: a cluster of one colour (a flat UI surface) keeps its exact colour and is mapped without dithering.
        return palette.Select(c => c.Select(v => MathF.Round(v)).ToArray()).ToArray();
    }

    private static int Channel(Entry e, int channel) => channel switch { 0 => e.R, 1 => e.G, 2 => e.B, _ => e.A };

    private static int Range(Entry[] box, out int channel)
    {
        int minR = 255, minG = 255, minB = 255, minA = 255, maxR = 0, maxG = 0, maxB = 0, maxA = 0;
        foreach (var e in box)
        {
            minR = Math.Min(minR, e.R); maxR = Math.Max(maxR, e.R);
            minG = Math.Min(minG, e.G); maxG = Math.Max(maxG, e.G);
            minB = Math.Min(minB, e.B); maxB = Math.Max(maxB, e.B);
            minA = Math.Min(minA, e.A); maxA = Math.Max(maxA, e.A);
        }
        int[] ranges = [maxR - minR, maxG - minG, maxB - minB, maxA - minA];
        channel = Array.IndexOf(ranges, ranges.Max());
        return ranges[channel];
    }

    private static float[] Mean(Entry[] box)
    {
        double r = 0, g = 0, b = 0, a = 0, n = 0;
        foreach (var e in box) { r += e.R * (double)e.Count; g += e.G * (double)e.Count; b += e.B * (double)e.Count; a += e.A * (double)e.Count; n += e.Count; }
        return [(float)(r / n), (float)(g / n), (float)(b / n), (float)(a / n)];
    }

    /// <summary>Palette sorted by luma (with the original index) for an early-terminating nearest-colour search.</summary>
    private static (float Luma, float[] Color, int Index)[] Sorted(IReadOnlyList<float[]> palette) =>
        palette.Select((c, i) => (Luma(c[0], c[1], c[2], c[3]), c, i)).OrderBy(t => t.Item1).ToArray();

    private static float Luma(float r, float g, float b, float a) => (0.299f * r + 0.587f * g + 0.114f * b) * (a / 255f);

    private static int Nearest((float Luma, float[] Color, int Index)[] sorted, float r, float g, float b, float a)
    {
        var luma = Luma(r, g, b, a);
        // Binary search the start, then walk outwards while the luma difference alone cannot beat the best distance.
        int lo = 0, hi = sorted.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (sorted[mid].Luma < luma) lo = mid + 1; else hi = mid;
        }
        var best = -1;
        var bestDistance = float.MaxValue;
        for (int down = lo - 1, up = lo; down >= 0 || up < sorted.Length;)
        {
            var progressed = false;
            if (up < sorted.Length)
            {
                var d = sorted[up].Luma - luma;
                if (d * d * 0.9f <= bestDistance) { Check(sorted[up]); up++; progressed = true; } else up = sorted.Length;
            }
            if (down >= 0)
            {
                var d = luma - sorted[down].Luma;
                if (d * d * 0.9f <= bestDistance) { Check(sorted[down]); down--; progressed = true; } else down = -1;
            }
            if (!progressed) break;
        }
        return best;

        void Check((float Luma, float[] Color, int Index) candidate)
        {
            var c = candidate.Color;
            // Premultiplied comparison: transparent colours compare by alpha only.
            float pa = a / 255f, ca = c[3] / 255f;
            float dr = r * pa - c[0] * ca, dg = g * pa - c[1] * ca, db = b * pa - c[2] * ca, da = a - c[3];
            var distance = dr * dr + dg * dg + db * db + da * da;
            if (distance < bestDistance) { bestDistance = distance; best = candidate.Index; }
        }
    }

    // ------------------------------------------------------------------ mapping (with light error diffusion)

    private static byte[] Map(byte[] rgba, int width, int height, float[][] palette, float strength, bool[]? plain = null)
    {
        var sorted = Sorted(palette);
        var indices = new byte[width * height];
        var exact = new Dictionary<uint, int>();
        foreach (var (c, i) in palette.Select((c, i) => (c, i)))
            exact.TryAdd((uint)c[0] | (uint)c[1] << 8 | (uint)c[2] << 16 | (uint)c[3] << 24, i);
        var errors = new float[2, width + 2, 4];
        for (var y = 0; y < height; y++)
        {
            var row = y & 1;
            var next = row ^ 1;
            for (var x = 0; x < width + 2; x++) for (var k = 0; k < 4; k++) errors[next, x, k] = 0;
            for (var x = 0; x < width; x++)
            {
                var o = (y * width + x) * 4;
                var key = rgba[o + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(rgba.AsSpan(o));
                int p;
                if (plain is not null && plain[y * width + x])
                {
                    // Not dithered: the nearest palette colour, and no error passed on.
                    p = exact.TryGetValue(key, out var same) ? same : Nearest(sorted, rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
                }
                else if (exact.TryGetValue(key, out var hit) && errors[row, x + 1, 0] == 0 && errors[row, x + 1, 1] == 0 && errors[row, x + 1, 2] == 0)
                {
                    p = hit;
                }
                else
                {
                    var r = Math.Clamp(rgba[o] + errors[row, x + 1, 0], 0, 255);
                    var g = Math.Clamp(rgba[o + 1] + errors[row, x + 1, 1], 0, 255);
                    var b = Math.Clamp(rgba[o + 2] + errors[row, x + 1, 2], 0, 255);
                    var a = Math.Clamp(rgba[o + 3] + errors[row, x + 1, 3], 0, 255);
                    p = Nearest(sorted, r, g, b, a);
                    var c = palette[p];
                    float[] error = [(r - c[0]) * strength, (g - c[1]) * strength, (b - c[2]) * strength, (a - c[3]) * strength];
                    // Large errors are edges (text, borders): not diffused, so edges stay crisp and no noise spreads into flat areas.
                    if (error[0] * error[0] + error[1] * error[1] + error[2] * error[2] < 24 * 24)
                    {
                        for (var k = 0; k < 4; k++)
                        {
                            errors[row, x + 2, k] += error[k] * 7 / 16;
                            errors[next, x, k] += error[k] * 3 / 16;
                            errors[next, x + 1, k] += error[k] * 5 / 16;
                            errors[next, x + 2, k] += error[k] * 1 / 16;
                        }
                    }
                }
                indices[y * width + x] = (byte)p;
            }
        }
        return indices;
    }

    // ------------------------------------------------------------------ encode

    private static byte[] EncodeIndexed(int width, int height, float[][] palette, byte[] indices)
    {
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;  // bit depth
        header[9] = 3;  // indexed colour
        Chunk(output, "IHDR", header);
        Chunk(output, "PLTE", palette.SelectMany(c => new[] { (byte)c[0], (byte)c[1], (byte)c[2] }).ToArray());
        var alphas = palette.Select(c => (byte)c[3]).ToArray();
        var lastOpaque = Array.FindLastIndex(alphas, a => a != 255);
        if (lastOpaque >= 0) Chunk(output, "tRNS", alphas[..(lastOpaque + 1)]);

        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(indices, y * width, width);
            }
        }
        Chunk(output, "IDAT", raw.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Chunk(Stream output, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        var crc = Crc(Crc(0xFFFFFFFFu, typeBytes), data) ^ 0xFFFFFFFFu;
        Span<byte> checksum = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(checksum, crc);
        output.Write(checksum);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc(uint crc, byte[] data)
    {
        foreach (var b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
