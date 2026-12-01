// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>
/// Structural analyzer cases found by spot checks on real Kotlin code (square/kotlinpoet): nested type parameters and receiver types,
/// annotations with nested arguments or over several lines, backtick class names.
/// </summary>
public sealed class StructuralImprovementTests
{
    [Fact]
    public void Kotlin_nested_generics_annotation_arguments_and_backtick_names()
    {
        const string P = "com.acme.util";
        var analysis = Analyze("src/main/kotlin/com/acme/util/Util.kt", Lines(
            "package com.acme.util",                                                              // 1
            "",                                                                                   // 2
            "internal inline fun <reified T : Enum<T>> Collection<T>.toEnumSet(): Set<T> =",      // 3
            "    EnumSet.copyOf(this)",                                                           // 4
            "",                                                                                   // 5
            "private fun <T> Map<String, Set<T>>.generateImports(prefix: String): List<String> {", // 6
            "    return emptyList()",                                                             // 7
            "}",                                                                                  // 8
            "",                                                                                   // 9
            "@Deprecated(\"use other\", ReplaceWith(\"other()\")) fun legacy() {}",               // 10
            "",                                                                                   // 11
            "@Suppress(",                                                                         // 12
            "    \"UNCHECKED_CAST\",",                                                            // 13
            ")",                                                                                  // 14
            "fun cast(x: Any): String = x as String",                                             // 15
            "",                                                                                   // 16
            "class `Weird-Name` {",                                                               // 17
            "    fun run() {}",                                                                   // 18
            "}",                                                                                  // 19
            "",                                                                                   // 20
            "fun String?.orEmptyText(): String = this ?: \"\""));                                // 21
        analysis.HasEntity($"function:{P}.toenumset", EntityKinds.Function, 3, 4);
        analysis.HasEntity($"function:{P}.generateimports", EntityKinds.Function, 6, 8);
        analysis.HasEntity($"function:{P}.legacy", EntityKinds.Function, 10, 10);
        analysis.HasEntity($"function:{P}.cast", EntityKinds.Function, 12, 15);
        analysis.HasEntity($"type:{P}.weird-name", EntityKinds.Class, 17, 19);
        analysis.HasEntity($"method:{P}.weird-name.run", EntityKinds.Method, 18, 18);
        analysis.HasEntity($"function:{P}.oremptytext", EntityKinds.Function, 21, 21);
    }
}
