// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Xml.Linq;
using ContextIndex.Core.Text;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The per-question budget of retrieved evidence is the <i>Evidence budget</i> in the UI and the docs; the API's validation message of
/// <c>PUT /api/v1/admin/chat/settings</c> called it the "context budget" (and so did seven of its translations).
/// </summary>
public sealed class EvidenceBudgetNamingTests
{
    private static Dictionary<string, string> Load(string code)
    {
        var file = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources",
            code == UiLanguages.DefaultCode ? "SharedResource.resx" : $"SharedResource.{code}.resx");
        return XDocument.Load(file).Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);
    }

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    [Fact]
    public void The_api_message_uses_the_name_of_the_ui()
    {
        Assert.StartsWith("The evidence budget plus", ServiceMessages.ChatBudgetExceedsContext, StringComparison.Ordinal);
        Assert.Equal(ServiceMessages.ChatBudgetExceedsContext, Load(UiLanguages.DefaultCode)["Svc_ChatBudgetExceedsContext"]);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_names_the_budget_in_the_message_like_its_field(string code)
    {
        PendingTranslations.SkipIfUiTextPending(code, "ChatContextBudget", "Svc_ChatBudgetExceedsContext");
        var resources = Load(code);
        // The field label without its unit, e.g. "Evidence budget (tokens)" -> "Evidence budget".
        var label = resources["ChatContextBudget"];
        var name = label[..label.IndexOf('(', StringComparison.Ordinal)].Trim();
        Assert.Contains(name.ToLowerInvariant(), resources["Svc_ChatBudgetExceedsContext"].ToLowerInvariant(), StringComparison.Ordinal);
    }
}
