// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.ExceptionServices;

namespace ContextIndex.Analyzers.Sql;

/// <summary>
/// Protection against stack overflows, which cannot be caught: ScriptDom parses and post-processes recursively
/// (one level per nested parenthesis and per binary operator of a chain such as <c>a OR b OR …</c>).
/// Analysis runs on a thread with a large stack, and ScriptDom is skipped for pathologically deep input.
/// </summary>
internal static class SqlStackGuard
{
    /// <summary>Reserved (not committed) stack for the analysis thread.</summary>
    private const int AnalysisStackBytes = 256 * 1024 * 1024;

    /// <summary>Maximum parenthesis nesting handed to ScriptDom.</summary>
    public const int MaxParenthesisDepth = 1_000;

    /// <summary>Maximum number of binary operators in one statement handed to ScriptDom.</summary>
    public const int MaxOperatorsPerStatement = 50_000;

    private static readonly HashSet<string> ChainOperators = new(StringComparer.OrdinalIgnoreCase)
    { "AND", "OR", "+", "-", "*", "/", "%", "||", "&", "|", "^", "=", "<>", "!=", "<", ">", "<=", ">=" };

    public static T RunWithLargeStack<T>(Func<T> work)
    {
        T result = default!;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        }, AnalysisStackBytes)
        {
            IsBackground = true,
            Name = "ContextIndex SQL analysis",
        };
        try
        {
            thread.Start();
        }
        catch (OutOfMemoryException)
        {
            // The large stack could not be reserved (e.g. constrained address space): run inline instead.
            return work();
        }
        thread.Join();
        failure?.Throw();
        return result;
    }

    /// <summary>
    /// True when the script is too deeply nested for ScriptDom. <paramref name="reason"/> describes the limit that was hit.
    /// </summary>
    public static bool IsTooDeepForScriptDom(IReadOnlyList<SqlToken> tokens, out string reason)
    {
        var depth = 0;
        var maxDepth = 0;
        var operators = 0;
        var maxOperators = 0;
        foreach (var token in tokens)
        {
            if (token.Kind == SqlTokenKind.Separator || token.IsPunct(";"))
            {
                maxOperators = Math.Max(maxOperators, operators);
                operators = 0;
                continue;
            }
            if (token.IsPunct("(")) maxDepth = Math.Max(maxDepth, ++depth);
            else if (token.IsPunct(")")) depth = Math.Max(0, depth - 1);
            else if (token.Kind is SqlTokenKind.Operator or SqlTokenKind.Word && ChainOperators.Contains(token.Text)) operators++;
        }
        maxOperators = Math.Max(maxOperators, operators);
        if (maxDepth > MaxParenthesisDepth)
        {
            reason = $"parentheses nested {maxDepth} levels deep";
            return true;
        }
        if (maxOperators > MaxOperatorsPerStatement)
        {
            reason = $"{maxOperators} operators in one statement";
            return true;
        }
        reason = "";
        return false;
    }
}
