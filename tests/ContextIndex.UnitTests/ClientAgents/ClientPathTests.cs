// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.UnitTests.ClientAgents;

/// <summary>
/// The rules for the relative paths of client agent manifests: relative, '/'-separated, NFC, no dot or empty segments, no control
/// characters, drive letters, backslashes or colons, length limits in UTF-8 bytes; Windows device names stay valid but not portable.
/// </summary>
public sealed class ClientPathTests
{
    [Theory]
    [InlineData("README.md")]
    [InlineData("src/app/Program.cs")]
    [InlineData(".gitignore")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData("a/b/c/d/e/f/g.txt")]
    [InlineData("docs/Überblick.md")]
    [InlineData("docs/日本語/説明.md")]
    [InlineData("emoji/😀.txt")]
    [InlineData("name with spaces/file .md")]
    [InlineData("...hidden")]
    [InlineData("a/..b/c..")]
    [InlineData("aux.c")]
    [InlineData("CON")]
    [InlineData("trailing.")]
    public void Valid_paths_are_accepted(string path)
    {
        Assert.Equal(ClientPathError.None, ClientPath.Validate(path));
        Assert.True(ClientPath.TryNormalize(path, out var normalized, out var error));
        Assert.Equal(path, normalized);
        Assert.Equal(ClientPathError.None, error);
    }

    [Theory]
    [InlineData(null, ClientPathError.Empty)]
    [InlineData("", ClientPathError.Empty)]
    [InlineData("   ", ClientPathError.Empty)]
    [InlineData("/etc/passwd", ClientPathError.Rooted)]
    [InlineData("\\\\server\\share\\x", ClientPathError.Rooted)]
    [InlineData("//server/share/x", ClientPathError.Rooted)]
    [InlineData("C:/Windows/win.ini", ClientPathError.DriveLetter)]
    [InlineData("c:relative.txt", ClientPathError.DriveLetter)]
    [InlineData("src\\app.cs", ClientPathError.Backslash)]
    [InlineData("file.txt:stream", ClientPathError.Colon)]
    [InlineData("a//b", ClientPathError.EmptySegment)]
    [InlineData("a/b/", ClientPathError.EmptySegment)]
    [InlineData("./a", ClientPathError.DotSegment)]
    [InlineData("a/./b", ClientPathError.DotSegment)]
    [InlineData("../secret", ClientPathError.DotSegment)]
    [InlineData("a/../../b", ClientPathError.DotSegment)]
    [InlineData("a/..", ClientPathError.DotSegment)]
    [InlineData("..", ClientPathError.DotSegment)]
    [InlineData(".", ClientPathError.DotSegment)]
    [InlineData("a\u0000b", ClientPathError.ControlCharacter)]
    [InlineData("line\nbreak", ClientPathError.ControlCharacter)]
    [InlineData("tab\there", ClientPathError.ControlCharacter)]
    [InlineData("del\u007f", ClientPathError.ControlCharacter)]
    [InlineData("c1\u0085", ClientPathError.ControlCharacter)]
    [InlineData("invoice\u202Etxt.exe", ClientPathError.BidiControl)]
    [InlineData("isolate\u2066x", ClientPathError.BidiControl)]
    [InlineData("nonchar\uFFFE", ClientPathError.InvalidUnicode)]
    [InlineData("nonchar\uFDD0", ClientPathError.InvalidUnicode)]
    public void Invalid_paths_are_rejected_with_their_reason(string? path, ClientPathError expected)
    {
        Assert.Equal(expected, ClientPath.Validate(path));
        Assert.False(ClientPath.IsValid(path));
    }

    [Fact]
    public void Lone_surrogates_are_invalid_unicode()
    {
        // Built at run time: attribute arguments cannot carry lone surrogates (they become U+FFFD in metadata).
        foreach (var path in new[] { "lone" + (char)0xD800 + "high", "lone" + (char)0xDC00 + "low", "end" + (char)0xD83D, (char)0xDE00 + "start" })
        {
            Assert.Equal(ClientPathError.InvalidUnicode, ClientPath.Validate(path));
            Assert.False(ClientPath.TryNormalize(path, out var normalized, out var error));
            Assert.Null(normalized);
            Assert.Equal(ClientPathError.InvalidUnicode, error);
        }
        Assert.Equal(ClientPathError.None, ClientPath.Validate("emoji/\uD83D\uDE00.txt"));
    }

    [Fact]
    public void Length_limits_count_utf8_bytes_not_characters()
    {
        var segment255 = new string('a', ClientPath.MaxSegmentBytes);
        Assert.Equal(ClientPathError.None, ClientPath.Validate(segment255));
        Assert.Equal(ClientPathError.SegmentTooLong, ClientPath.Validate(segment255 + "a"));
        // 128 'ü' are 128 characters but 256 UTF-8 bytes.
        Assert.Equal(ClientPathError.SegmentTooLong, ClientPath.Validate(new string('ü', 128)));
        Assert.Equal(ClientPathError.None, ClientPath.Validate(new string('ü', 127)));

        var segments = Enumerable.Repeat(new string('x', 99), 10).ToList(); // 10 × 99 + 9 separators = 999 bytes
        segments.Add(new string('y', 25)); // + 1 + 25 = 1025
        Assert.Equal(ClientPathError.PathTooLong, ClientPath.Validate(string.Join('/', segments)));
        segments[^1] = new string('y', 24); // exactly 1024
        var exact = string.Join('/', segments);
        Assert.Equal(ClientPath.MaxPathBytes, Encoding.UTF8.GetByteCount(exact));
        Assert.Equal(ClientPathError.None, ClientPath.Validate(exact));
    }

    [Fact]
    public void Nfd_names_are_normalized_to_nfc_and_rejected_unnormalized()
    {
        const string nfd = "docs/Cafe\u0301/re\u0301sume\u0301.md"; // macOS file systems report decomposed names
        const string nfc = "docs/Caf\u00E9/r\u00E9sum\u00E9.md";
        Assert.NotEqual(nfc, nfd);
        Assert.Equal(ClientPathError.InvalidUnicode, ClientPath.Validate(nfd));
        Assert.Equal(nfc, ClientPath.Normalize(nfd));
        Assert.True(ClientPath.TryNormalize(nfd, out var normalized, out _));
        Assert.Equal(nfc, normalized);
        Assert.Equal(ClientPathError.None, ClientPath.Validate(normalized));
        // Hangul syllables decomposed into jamo.
        Assert.Equal("\uD55C\uAE00.md", ClientPath.Normalize("\u1112\u1161\u11AB\u1100\u1173\u11AF.md"));
    }

    [Fact]
    public void Nfd_and_nfc_spellings_of_one_name_conflict()
    {
        var conflicts = ClientPath.FindConflicts(["docs/caf\u00E9.md", "docs/cafe\u0301.md", "docs/other.md"]);
        var conflict = Assert.Single(conflicts);
        Assert.Equal("docs/cafe\u0301.md", conflict.Path);
        Assert.Equal("docs/caf\u00E9.md", conflict.ConflictsWith);
        Assert.Equal(ClientRejectionReasons.UnicodeConflict, conflict.Reason);
    }

    [Fact]
    public void Repeats_and_case_variants_conflict_as_configured()
    {
        string[] paths = ["src/A.md", "src/a.md", "src/A.md", "src/b.md"];
        var caseSensitive = ClientPath.FindConflicts(paths);
        Assert.Equal(ClientRejectionReasons.Duplicate, Assert.Single(caseSensitive).Reason);

        var caseInsensitive = ClientPath.FindConflicts(paths, caseSensitive: false);
        Assert.Equal(2, caseInsensitive.Count);
        Assert.Equal(("src/a.md", "src/A.md", ClientRejectionReasons.CaseConflict), (caseInsensitive[0].Path, caseInsensitive[0].ConflictsWith, caseInsensitive[0].Reason));
        Assert.Equal(ClientRejectionReasons.Duplicate, caseInsensitive[1].Reason);
        Assert.Equal(ClientPath.CaseFoldKey("Docs/Überblick.md"), ClientPath.CaseFoldKey("docs/überblick.MD"));
    }

    [Theory]
    [InlineData("CON", true)]
    [InlineData("con", true)]
    [InlineData("Con.txt", true)]
    [InlineData("PRN", true)]
    [InlineData("aux.c", true)]
    [InlineData("AUX.H", true)]
    [InlineData("nul", true)]
    [InlineData("nul.tar.gz", true)]
    [InlineData("COM1", true)]
    [InlineData("com9.log", true)]
    [InlineData("COM0", true)]
    [InlineData("LPT1", true)]
    [InlineData("lpt9.txt", true)]
    [InlineData("COM\u00B9", true)]
    [InlineData("LPT\u00B3.txt", true)]
    [InlineData("CONIN$", true)]
    [InlineData("conout$", true)]
    [InlineData("CON ", true)]
    [InlineData("CON .txt", true)]
    [InlineData("CONSOLE", false)]
    [InlineData("COM10", false)]
    [InlineData("LPT", false)]
    [InlineData("auxiliary.c", false)]
    [InlineData("my-con.txt", false)]
    [InlineData("null", false)]
    [InlineData(".con", false)]
    [InlineData("readme.md", false)]
    public void Windows_reserved_names_are_detected(string segment, bool reserved) =>
        Assert.Equal(reserved, ClientPath.IsWindowsReservedName(segment));

    [Theory]
    [InlineData("src/Program.cs", true)]
    [InlineData("drivers/aux.c", false)]
    [InlineData("CON/readme.md", false)]
    [InlineData("docs/trailing.", false)]
    [InlineData("docs/trailing ", false)]
    [InlineData("what?.md", false)]
    [InlineData("a<b>.md", false)]
    [InlineData("pipe|name", false)]
    [InlineData("star*.md", false)]
    [InlineData("quote\".md", false)]
    [InlineData("docs/Überblick.md", true)]
    public void Windows_reserved_names_are_valid_but_not_portable(string path, bool portable)
    {
        Assert.Equal(ClientPathError.None, ClientPath.Validate(path));
        Assert.Equal(portable, ClientPath.IsPortable(path));
    }

    [Fact]
    public void Windows_separators_are_converted_only_when_asked()
    {
        Assert.Equal("src\\app.cs", ClientPath.Normalize("src\\app.cs"));
        Assert.Equal("src/app.cs", ClientPath.Normalize("src\\app.cs", backslashIsSeparator: true));
        Assert.True(ClientPath.TryNormalize("src\\sub\\app.cs", out var normalized, out _, backslashIsSeparator: true));
        Assert.Equal("src/sub/app.cs", normalized);
        Assert.False(ClientPath.TryNormalize("..\\outside.txt", out normalized, out var error, backslashIsSeparator: true));
        Assert.Null(normalized);
        Assert.Equal(ClientPathError.DotSegment, error);
    }

    [Fact]
    public void File_name_is_the_last_segment()
    {
        Assert.Equal("Program.cs", ClientPath.FileName("src/app/Program.cs"));
        Assert.Equal("README.md", ClientPath.FileName("README.md"));
    }

    /// <summary>
    /// Random paths built from an alphabet rich in the dangerous characters: validation never throws, and every accepted path is NFC,
    /// relative, without dot or empty segments, control characters or separators other than '/', and within the byte limits.
    /// </summary>
    [Fact]
    public void Fuzzed_paths_never_throw_and_accepted_paths_hold_every_rule()
    {
        var random = new Random(20261210);
        string[] pieces =
        [
            "a", "B", "z", "0", "9", ".", "..", "/", "//", "\\", ":", " ", "-", "_", "~", "$", "*", "?", "<", "|", "\"", "\u0000", "\n",
            "\r", "\t", "\u007f", "\u0085", "\u00E9", "e\u0301", "\u1100\u1161", "\uD800", "\uDC00", "\uD83D\uDE00", "\uFFFE", "\uFDD0",
            "\u202E", "\u2066", "\u200B", "\uFEFF", "C:", "CON", "aux", "COM1", "\u00DF", "\u0130", "\u03A3", "\u05D0", "\u0627", "\u4E2D",
            "\u00A0",
        ];
        var accepted = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var builder = new StringBuilder();
            var count = random.Next(0, 24);
            for (var j = 0; j < count; j++) builder.Append(pieces[random.Next(pieces.Length)]);
            if (random.Next(50) == 0) builder.Append(new string('x', random.Next(200, 1200)));
            var raw = builder.ToString();

            var error = ClientPath.Validate(raw);
            var ok = ClientPath.TryNormalize(raw, out var normalized, out var normalizeError, backslashIsSeparator: random.Next(2) == 0);
            _ = ClientPath.IsValid(normalized);
            _ = ClientPath.FindConflicts([raw, raw.ToUpperInvariant()], caseSensitive: false);
            if (error == ClientPathError.None)
            {
                accepted++;
                AssertHoldsEveryRule(raw);
                Assert.True(ClientPath.IsPortable(raw) || raw.Split('/').Any(s => ClientPath.IsWindowsReservedName(s) || s.EndsWith('.') || s.EndsWith(' ') || s.AsSpan().IndexOfAny("<>\"|?*") >= 0));
            }
            if (ok)
            {
                Assert.Equal(ClientPathError.None, normalizeError);
                AssertHoldsEveryRule(normalized!);
                // Normalizing is idempotent.
                Assert.Equal(normalized, ClientPath.Normalize(normalized));
            }
            else
            {
                Assert.NotEqual(ClientPathError.None, normalizeError);
                Assert.Null(normalized);
            }
        }
        Assert.True(accepted > 100, $"only {accepted} fuzzed paths were valid; the fuzzer does not exercise the accepting branch");
    }

    private static void AssertHoldsEveryRule(string path)
    {
        Assert.False(string.IsNullOrWhiteSpace(path));
        Assert.True(path.IsNormalized(NormalizationForm.FormC));
        Assert.False(path.StartsWith('/'));
        Assert.DoesNotContain('\\', path);
        Assert.DoesNotContain(':', path);
        Assert.DoesNotContain(path, char.IsControl);
        Assert.True(Encoding.UTF8.GetByteCount(path) <= ClientPath.MaxPathBytes);
        foreach (var segment in path.Split('/'))
        {
            Assert.NotEmpty(segment);
            Assert.NotEqual(".", segment);
            Assert.NotEqual("..", segment);
            Assert.True(Encoding.UTF8.GetByteCount(segment) <= ClientPath.MaxSegmentBytes);
        }
        // The path round-trips through UTF-8 unchanged (no lone surrogates).
        Assert.Equal(path, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(path)));
    }
}
