// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using ZXing;
using ZXing.QrCode.Internal;
using QrEncoder = ZXing.QrCode.Internal.Encoder;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// A QR code as SVG path data: <see cref="Size"/> modules per side including a quiet zone of <see cref="QrCodes.QuietZone"/> modules,
/// the dark modules in <see cref="Path"/> (one rectangle per horizontal run).
/// </summary>
public sealed record QrCodeData(int Size, string Path);

/// <summary>
/// Encodes text (a link) as a QR code on the server, without network access: the support page draws every QR code the same way, as
/// crisp vector modules that follow the configured link (<see cref="QrCode"/>). Error correction M, byte mode without an ECI segment
/// (links are ASCII). Short links use at least version 4 (33 modules, as the Stripe link needs), so the maintainer's links get codes of
/// the same density and size.
/// </summary>
public static class QrCodes
{
    /// <summary>Quiet zone drawn by the SVG; the white plate around it adds the rest of the standard four modules.</summary>
    public const int QuietZone = 2;

    public const int MinimumVersion = 4;

    // The support links come from configuration: a handful of entries per process.
    private static readonly ConcurrentDictionary<string, QrCodeData> Cache = new(StringComparer.Ordinal);

    /// <summary>The code of <paramref name="text"/>; with <paramref name="cache"/> false (secrets) it is encoded every time and never kept.</summary>
    public static QrCodeData Create(string text, bool cache = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (!cache) return Encode(text);
        return Cache.Count < 64 ? Cache.GetOrAdd(text, Encode) : Encode(text);
    }

    private static QrCodeData Encode(string text)
    {
        var hints = new Dictionary<EncodeHintType, object> { [EncodeHintType.DISABLE_ECI] = true, [EncodeHintType.CHARACTER_SET] = "UTF-8" };
        var code = QrEncoder.encode(text, ErrorCorrectionLevel.M, hints);
        if (code.Version.VersionNumber < MinimumVersion)
        {
            hints[EncodeHintType.QR_VERSION] = MinimumVersion;
            code = QrEncoder.encode(text, ErrorCorrectionLevel.M, hints);
        }
        var matrix = code.Matrix;
        var path = new StringBuilder();
        for (var y = 0; y < matrix.Height; y++)
        {
            var x = 0;
            while (x < matrix.Width)
            {
                if (matrix[x, y] != 1) { x++; continue; }
                var start = x;
                while (x < matrix.Width && matrix[x, y] == 1) x++;
                var run = x - start;
                path.Append(CultureInfo.InvariantCulture, $"M{start + QuietZone} {y + QuietZone}h{run}v1h-{run}z");
            }
        }
        return new QrCodeData(matrix.Width + 2 * QuietZone, path.ToString());
    }
}
