// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary><see cref="TextDirection"/>: the majority of the words decides the direction of content, not its first letter.</summary>
public sealed class TextDirectionTests
{
    [Theory]
    [InlineData("ContextIndex يقوم بفهرسة الكود البرمجي في المشروع.", "rtl")]
    [InlineData("استخدم الدالة getUserById في الملف UserService.", "rtl")]
    [InlineData("Use the parameter from the URL.", "ltr")]
    [InlineData("The Arabic word مرحبا means hello.", "ltr")]
    [InlineData("`src/app.ts`: الملف الرئيسي", "rtl")]
    [InlineData("``a ` b c d e f`` الملف الرئيسي", "rtl")]
    [InlineData("```\nvar a = new object();\n```\nما هذا؟", "rtl")]
    [InlineData("راجع https://example.org/a/b http://example.org www.example.org mailto:a@example.org", "rtl")]
    [InlineData("انظرhttps://example.org", "rtl")]
    [InlineData("[S1] [P2, W3] [M4; D5] الطلب", "rtl")]
    [InlineData("1 2 3 4.5 100% الطلب", "rtl")]
    [InlineData("שלום עולם from the Docker image", "ltr")]
    [InlineData("Docker هو منصة", "rtl")]
    // A tie: the first letter decides.
    [InlineData("Docker هو", "ltr")]
    [InlineData("هو Docker", "rtl")]
    // One word counts once, by its first letter.
    [InlineData("بـDocker و API", "rtl")]
    [InlineData("Close it.", "ltr")]
    [InlineData("Ünïcode Ελληνικά", "ltr")]
    public void The_direction_is_the_one_most_words_have(string text, string direction) => Assert.Equal(direction, TextDirection.Of(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("42 + 7 = 49 ✓")]
    [InlineData("`orders.cs` [P1] https://example.org")]
    public void Without_a_letter_the_surrounding_direction_stays(string? text) => Assert.Null(TextDirection.Of(text));
}
