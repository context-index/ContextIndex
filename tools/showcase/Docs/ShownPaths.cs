namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The local paths of the documentation screenshots. The data directories of the hosts (<c>&lt;work&gt;/data</c>,
/// <c>&lt;work&gt;/data-admin</c>, <c>&lt;work&gt;/data-setup</c>, ...) and the clones of the example projects (<c>&lt;work&gt;/repos</c>)
/// lie in the work folder, usually under the user profile. Every capture (<see cref="DocsShots"/>) replaces them in the page's text,
/// field values and tooltips with <see cref="DataDirectory"/> and <see cref="SourcesRoot"/> before it is taken, in every step, so
/// the screenshots show the same neutral paths whatever machine and work folder generated them. Source files of the checkout in a stack
/// trace (an error entry of the logs) are shown as a release build with deterministic source paths shows them (<see cref="BuildRoot"/>).
/// </summary>
public sealed class ShownPaths(string workDirectory, string? repositoryRoot = null)
{
    /// <summary>The data directory as the screenshots show it.</summary>
    public const string DataDirectory = @"D:\ContextIndex\data";

    /// <summary>The folder of the example projects' clones as the screenshots show it.</summary>
    public const string SourcesRoot = @"D:\src";

    /// <summary>The checkout's path in stack traces as a release build shows it: <c>/_/src/ContextIndex.Mcp/KnowledgeTools.cs</c>.</summary>
    public const string BuildRoot = "/_";

    /// <summary>
    /// Replaces the local paths in the page (texts, field values, placeholders and tooltips). Both slash forms and any letter case are
    /// matched; a data directory is matched with its suffix (<c>data-admin</c>), the rest of a path (<c>\gin\docs</c>) is kept.
    /// </summary>
    public Task ApplyAsync(IPage page) => page.EvaluateAsync("""
        ([work, data, sources, checkout, build]) => {
            const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
            const pathOf = p => p.replace(/[\\/]+$/, '').split(/[\\/]/).map(esc).join('[\\\\/]');
            const root = pathOf(work);
            const rules = [
                [new RegExp(root + '[\\\\/]data(?:-[A-Za-z0-9]+)*(?![\\w-])', 'gi'), () => data],
                [new RegExp(root + '[\\\\/]repos(?![\\w-])', 'gi'), () => sources],
            ];
            // A source file of the checkout (a stack trace): /_ and the rest of its path with forward slashes.
            if (checkout) rules.push([new RegExp(pathOf(checkout) + '((?:[\\\\/][^\\s\\\\/:"\']+)*)', 'gi'), (_, rest) => build + rest.replace(/\\/g, '/')]);
            const swap = t => { for (const [from, to] of rules) t = t.replace(from, to); return t; };
            const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
            while (walker.nextNode()) {
                const n = walker.currentNode;
                const s = swap(n.textContent);
                if (s !== n.textContent) n.textContent = s;
            }
            for (const i of document.querySelectorAll('input, textarea')) { const s = swap(i.value); if (s !== i.value) i.value = s; }
            for (const e of document.querySelectorAll('[title]')) { const s = swap(e.title); if (s !== e.title) e.title = s; }
            for (const e of document.querySelectorAll('[placeholder]')) {
                const p = e.getAttribute('placeholder'), s = swap(p);
                if (s !== p) e.setAttribute('placeholder', s);
            }
        }
        """, new[] { Path.GetFullPath(workDirectory), DataDirectory, SourcesRoot, repositoryRoot is null ? "" : Path.GetFullPath(repositoryRoot), BuildRoot });
}
