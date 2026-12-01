// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Shell scripts (sh, Bash): functions (<c>name()</c>, <c>function name</c>, also inside top-level conditionals), the commands that
/// call them and the scripts loaded with <c>source</c>/<c>.</c>, whose functions a script may call.
/// </summary>
internal sealed class BashSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        if (type != "function_definition" || !IsTopLevel(container) || Field(node, "name") is not { } name) return false;
        var function = Declare(EntityKinds.Function, name.Text, node, name, container, hasBody: true);
        Walk(Field(node, "body"), container, function, declarations: false);
        return true;
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        if (type != "command" || Field(node, "name") is not { } commandName) return;
        var name = commandName.Text;
        if (name.Length == 0 || name.IndexOfAny(['$', '/', '`', '"', '\'', '=']) >= 0) return;
        if (name is "source" or ".")
        {
            var argument = Fields(node, "argument").FirstOrDefault();
            if (argument is not null && LibraryModule(CodeModules.RelativeKey(argument.Text.Trim('"', '\''), Path, Profile, stripVariables: true)) is { } module)
                File.WildcardModules.Add(module);
            return;
        }
        AddCall(caller, CallForm.Name, null, name, node);
    }
}
