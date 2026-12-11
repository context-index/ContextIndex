// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

internal static partial class CitationResources
{
    internal const string Template = "contextindex://project/{projectId}/file/{+path}";

    internal static IMcpServerBuilder WithCitations(this IMcpServerBuilder builder) => builder
        .WithPrompts<CitationPrompts>(KnowledgeTools.NewToolSerializerOptions())
        .WithListResourceTemplatesHandler((_, _) => ValueTask.FromResult(new ListResourceTemplatesResult
        {
            ResourceTemplates = [new ResourceTemplate { UriTemplate = Template, Name = "Indexed file", MimeType = "text/plain" }],
        }))
        .WithReadResourceHandler(async (context, ct) =>
        {
            var uri = context.Params?.Uri ?? "";
            var match = FileUri().Match(uri);
            if (!match.Success) throw Missing();
            var project = DecodeSegment(match.Groups[1].Value);
            var path = string.Join('/', match.Groups[2].Value.Split('/').Select(DecodeSegment));
            int? first = Line(match.Groups[3]);
            int? last = Line(match.Groups[4]) ?? first;
            if (last < first) throw Missing();
            using var services = context.Services!.CreateScope();
            var access = await services.ServiceProvider.GetRequiredService<IMcpAccessContext>().GetScopeAsync(ct);
            if (!access.IsAuthenticated) throw Missing();
            try
            {
                var documents = services.ServiceProvider.GetRequiredService<DocumentService>();
                var scope = access with { Channel = "mcp" };
                var document = await documents.GetAsync(scope, null, project, path, first, last, DocumentService.HardMaxLines, false, ct);
                if (first > document.TotalLines) throw Missing();
                var end = Math.Min(last ?? document.TotalLines, document.TotalLines);
                var indexedAt = document.Document.IndexedAt;
                var text = new System.Text.StringBuilder();
                while (true)
                {
                    if (text.Length + (long)document.Content.Length > 4 * 1024 * 1024 ||
                        (document.Truncated && document.Content.Length >= DocumentService.HardMaxCharacters))
                        throw new McpProtocolException("This indexed passage is too large. Request a smaller line range.", McpErrorCode.InvalidParams);
                    text.Append(document.Content);
                    if (document.EndLine >= end) break;
                    text.Append('\n');
                    document = await documents.GetAsync(scope, document.Document.DocumentId, null, null, document.EndLine + 1,
                        end, DocumentService.HardMaxLines, false, ct);
                    if (document.Document.IndexedAt != indexedAt || document.TotalLines < end) throw Missing();
                }
                return new ReadResourceResult { Contents = [new TextResourceContents { Uri = uri, Text = text.ToString(), MimeType = "text/plain" }] };
            }
            catch (Exception ex) when (ex is NotFoundException or AccessDeniedException or ArgumentException)
            {
                throw Missing();
            }
        });

    // Match the raw protocol string before System.Uri can collapse dot segments.
    [GeneratedRegex(@"\Acontextindex://project/([^/#?]+)/file/([^?#]+)(?:#L([0-9]+)(?:-L([0-9]+))?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileUri();

    private static string DecodeSegment(string encoded)
    {
        var value = Uri.UnescapeDataString(encoded);
        if (!CitationFormatter.IsRelativePath(value) || value.Contains('/') || value.Trim() != value) throw Missing();
        return value;
    }

    private static int? Line(Group group) => !group.Success ? null :
        int.TryParse(group.Value, out var number) && number > 0 ? number : throw Missing();

    private static McpProtocolException Missing() => new("Indexed file not found.", McpErrorCode.ResourceNotFound);
}
