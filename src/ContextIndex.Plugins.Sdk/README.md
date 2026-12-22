<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# ContextIndex plugin contracts

This project defines the contracts shared by ContextIndex and its first-party plugins. The host supplies the contract assembly at runtime. For package installation and approval, see [Plugins](../../docs-site/docs/administration/plugins.mdx).

## Conditional deletion in plugin API 1.7

Use `IPluginHost.DataStore.DeleteAsync(key, ifMatch: entry.ETag, cancellationToken: cancellationToken)`
to delete the version returned by a read or write. The host checks the stored version as part of the delete
on SQLite and PostgreSQL. The method returns `true` if it deleted the entry and `false` if it found no
stored entry, including when another writer deleted it first. If a different version exists, the method
throws `PluginDataConflictException` with its `CurrentETag`. Read the entry again before deciding whether
to retry.

ETags are opaque and identify an entry even when a key is deleted and recreated with the same value.
Refresh any cached ETags after upgrading a host from plugin API 1.6. Plugins that rely on atomic
conditional deletion declare `"pluginApiMinorVersion": 7` in their manifest.

## Chat attachments in plugin API 1.10

The `chat-attachments` extension point gives the AI chat images and files. Register one `IChatAttachmentHandler` per kind (`image`,
`file`) and declare `"pluginApiMinorVersion": 10` with the capability `chat-attachments`; administrators switch the handlers on under
Administration > Plugins > Extension points. A licence that lists features needs `chat-images` for the image handler and `chat-files`
for the file handler.

```csharp
public sealed class Images : IChatAttachmentHandler
{
    public string Id => "images";
    public string DisplayName => "Images in chat";
    public string Kind => ChatAttachmentKinds.Image;
    public IReadOnlyList<string> Extensions => [".png", ".jpg", ".jpeg"];
    public Task<ChatAttachmentDecision> AcceptAsync(ChatAttachmentFile file, CancellationToken cancellationToken) =>
        Task.FromResult(new ChatAttachmentDecision());   // or a rejection, or smaller bytes to store
    public Task<ChatAttachmentInput> PrepareAsync(ChatAttachmentFile file, Func<CancellationToken, Task<string?>> extractTextAsync,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ChatAttachmentInput(Images: [new ChatAttachmentImage(file.MediaType, file.Content.ToArray())]));
}
// In Register: registration.AddExtension(new Images());
```

The host does the security work: it checks the type by the content, limits size, number and quota, stores the bytes per conversation,
never serves them back, deletes them with the conversation, audits, and marks what `PrepareAsync` returns as untrusted data. For files,
`extractTextAsync` returns the text of PDF, Office and text files (installed text recognition included).

## Client sync folders in plugin API 1.9

Plugin API 1.9 adds two values for the client agent, which syncs folders from employees' computers into personal projects:

- `GitMode.ClientSync` (`5`): the source folder of a personal project whose files a client agent uploads. The server never reads a local
  path or a repository for such a folder. A connector or plugin that switches over `GitMode` treats an unknown value as "not mine".
- The index run trigger `client-sync` (`IndexRunInfo.Trigger`, the schedule and admission policies): a run started after a client agent
  committed a sync session.

Plugins of plugin API 1.8 and earlier work unchanged; they never see such a folder unless they enumerate every folder of a project. Declare
`"pluginApiMinorVersion": 9` only when your plugin relies on these values.

## Linked projects in plugin API 1.8

Declare `"pluginApiMinorVersion": 8` in the manifest. An analyzer reads the links of the project it analyses and checks keys of the projects it
links to through `AnalysisContext.LinkedProjects` or `CorpusContext.LinkedProjects` (`ILinkedProjects`). A plugin page reads the links of the
current project with `await request.GetProjectLinksAsync(cancellationToken)`. All of it is read-only and limited to the current project.

```csharp
// One call for all candidates (up to 1,000 keys); a project that is not linked answers Linked = false without data.
var answer = await context.LinkedProjects.LookupKeysAsync("upstream", candidateKeys, cancellationToken);
foreach (var key in answer.Keys.Where(k => k.Exists))
    analysis.Relations.Add(new ExtractedRelation { FromKey = ownKey, ToKey = key.Key, TargetProjectId = "upstream", Kind = "translated-from" });
```

A relation whose `TargetProjectId` key does not exist in the linked project is dropped by the host and counted in the run summary. Plugins of
plugin API 1.7 and earlier work unchanged.

## Live project state in plugin API 1.7

Declare `"pluginApiMinorVersion": 7` in the manifest and call `await request.GetProjectsAsync(cancellationToken)` in
`IUiContributionProvider.GetAvailabilityAsync` or while rendering a `UiContributionKinds.Page`. The host checks the viewer's read
access, including any project restrictions on their API key. The result includes disabled projects if the viewer can read them. Each
call reads the current state. Availability answers that use this method are evaluated on each request.

| `UiProjectState` property | Value |
|---|---|
| `Id`, `Name`, `Enabled` | Project ID, display name and whether the project is enabled. |
| `IndexingMode` | Configured mode. `Inherit` uses the installation's default. The other modes are `Manual`, `Interval` and `Watch`. |
| `LastSuccessfulIndexAt` | Finish time of the most recent successful or completed-with-errors run. `null` means no such run has finished. |
| `IndexingState` | `Running`, `Paused`, `Queued` or `Idle`, in order of precedence. |
| `DocumentCount` | Current number of indexed documents. `null` means the knowledge store could not be read. |

The reader works during the callback for the selected, licensed provider. It returns an empty list for anonymous viewers and when called
after the callback ends. The operation gives the plugin a read-only projection of the project state.

Build a `UiTable` from the results to display them with the host's existing components. For example, a page can receive translated
labels and render the current document count like this.

```csharp
var projects = await request.GetProjectsAsync(cancellationToken);
return new UiContent([new UiTable(caption, [projectLabel, documentsLabel],
    projects.Select(project => (IReadOnlyList<string>)[project.Name,
        project.DocumentCount?.ToString("N0", culture) ?? unavailableLabel]).ToList()) { Key = "project-counts" }]);
```
