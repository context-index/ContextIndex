using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>A tool call planned before the model answers.</summary>
public sealed record PlannedToolCall(string Tool, JsonObject Arguments);

/// <summary>What the question asks for, as far as the project tools can answer it.</summary>
public sealed record ToolPlan(IReadOnlyList<PlannedToolCall> Calls, bool AsksForProjects)
{
    public static ToolPlan None { get; } = new([], false);
}

/// <summary>
/// The deterministic pre-step for questions about project data, for every model (also those that cannot call tools themselves): "which
/// projects do I have", "how many classes are in Shop and how many files", "list the tables", "where is OrderService.cs", "show
/// docs/setup.md". Keywords in the nine UI languages; projects are recognized by id or name within the authorized scope only. Questions it
/// does not recognize get no calls (the passages of the search and the projects-in-scope block still apply).
/// </summary>
public static partial class ProjectQuestionRouter
{
    private const int MaxProjects = 4;

    public static ToolPlan Plan(string question, IReadOnlyList<ProjectInScope> projects)
    {
        if (string.IsNullOrWhiteSpace(question) || projects.Count == 0) return ToolPlan.None;
        var text = question.Length > 2000 ? question[..2000] : question;
        var lower = text.ToLowerInvariant();
        var calls = new List<PlannedToolCall>();
        var mentioned = Mentioned(lower, projects);
        var targets = mentioned.Count > 0 ? mentioned : projects.Count == 1 ? [projects[0]] : [];
        var asksForProjects = ProjectsIntent().IsMatch(lower);

        var counting = CountIntent().IsMatch(lower);
        var listing = ListIntent().IsMatch(lower);
        var kinds = KindWords(lower);
        var files = FileWords().IsMatch(lower);
        var statistics = StatisticsIntent().IsMatch(lower);

        // Counts and statistics: one statistics call per project (it contains files by type, entities by kind, folders and disk files).
        if ((counting && (kinds.Count > 0 || files)) || statistics)
        {
            var statisticsTargets = targets.Count > 0 ? targets : projects;
            foreach (var project in statisticsTargets.Take(MaxProjects))
                calls.Add(Call(ChatTools.ProjectStatistics, ("project", project.Id)));
        }
        // "Which classes ...", "list the tables of ...": the entities themselves.
        if (listing && kinds.Count > 0 && !counting)
        {
            foreach (var kind in kinds.Take(2))
            {
                if (targets.Count == 0) calls.Add(Call(ChatTools.FindEntities, ("kind", kind)));
                else foreach (var project in targets.Take(MaxProjects)) calls.Add(Call(ChatTools.FindEntities, ("project", project.Id), ("kind", kind)));
            }
        }
        // Globs and file names: find or read files.
        var paths = PathToken().Matches(text).Select(m => m.Value.Trim('`', '"', '\'', '(', ')', ',', ';', ':', '?', '!')).Where(p => p.Length > 2)
            .Where(p => !p.StartsWith("http", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        foreach (var glob in GlobToken().Matches(text).Select(m => m.Value).Where(g => (g.Contains('.') || g.Contains('/')) && g.Any(char.IsLetterOrDigit))
                     .Distinct(StringComparer.Ordinal).Take(2))
            calls.Add(targets.Count == 1 ? Call(ChatTools.FindFiles, ("project", targets[0].Id), ("pattern", glob)) : Call(ChatTools.FindFiles, ("pattern", glob)));
        if (paths.Count > 0)
        {
            var read = ReadIntent().IsMatch(lower);
            var find = FindIntent().IsMatch(lower);
            foreach (var path in paths.Where(p => !p.Contains('*')))
            {
                if (read) calls.Add(targets.Count == 1 ? Call(ChatTools.ReadFile, ("project", targets[0].Id), ("path", path)) : Call(ChatTools.ReadFile, ("path", path)));
                else if (find) calls.Add(targets.Count == 1 ? Call(ChatTools.FindFiles, ("project", targets[0].Id), ("pattern", path)) : Call(ChatTools.FindFiles, ("pattern", path)));
            }
        }
        return new ToolPlan(calls.DistinctBy(c => c.Tool + c.Arguments.ToJsonString()).Take(6).ToList(), asksForProjects);
    }

    /// <summary>Projects of the scope named in the question (id, name, or the name without spaces), in order of the scope.</summary>
    internal static List<ProjectInScope> Mentioned(string lower, IReadOnlyList<ProjectInScope> projects)
    {
        var words = Word().Matches(lower).Select(m => m.Value).ToList();
        var compactWords = words.Select(ProjectKnowledgeTools.Compact).ToHashSet(StringComparer.Ordinal);
        var compactText = ProjectKnowledgeTools.Compact(lower);
        var result = new List<ProjectInScope>();
        foreach (var project in projects)
        {
            var id = project.Id.ToLowerInvariant();
            var name = project.Name.ToLowerInvariant();
            var compactName = ProjectKnowledgeTools.Compact(project.Name);
            var named = WholeWord(lower, id) || WholeWord(lower, name)
                        || (compactName.Length >= 4 && (compactWords.Contains(compactName) || (compactName.Length >= 8 && compactText.Contains(compactName, StringComparison.Ordinal))))
                        || (ProjectKnowledgeTools.Compact(id) is { Length: >= 4 } compactId && compactWords.Contains(compactId));
            if (named) result.Add(project);
        }
        return result;
    }

    private static bool WholeWord(string text, string value)
    {
        if (value.Length < 3) return false;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var end = index + value.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after) return true;
            index = end;
        }
        return false;
    }

    /// <summary>Entity kinds named in the question ("classes", "Tabellen", "méthodes").</summary>
    internal static List<string> KindWords(string lower)
    {
        var result = new List<string>();
        foreach (Match match in Word().Matches(lower))
        {
            if (match.Value.Length < 4) continue;
            if (ProjectKnowledgeTools.EntityKindsFor(match.Value, allowIdentifier: false) is { } kinds)
            {
                var kind = kinds[0];
                // "type(s)" is too generic as a question word ("all types of files").
                if (kinds.Count > 2 || kind == Core.Knowledge.EntityKinds.Section) continue;
                if (!result.Contains(kind, StringComparer.Ordinal)) result.Add(kind);
            }
        }
        return result;
    }

    private static PlannedToolCall Call(string tool, params (string Name, string Value)[] arguments)
    {
        var json = new JsonObject();
        foreach (var (name, value) in arguments) json[name] = value;
        return new PlannedToolCall(tool, json);
    }

    [GeneratedRegex(@"\b(?:how\s+many|how\s+much|number\s+of|count\s+(?:of|the|all)|total\s+(?:number|count)|wie\s+viele|wieviele|anzahl|combien|nombre\s+de|cu[aá]nt[oa]s|n[uú]mero\s+de|quant[ie]|quant[oa]s|kaç|πόσ[αεοη]ς?|πόσοι)\b|كم|عدد", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex CountIntent();

    [GeneratedRegex(@"\b(?:which|list|show|name|what\s+are\s+the|welche|liste|zeig|nenne|quels|quelles|liste|affiche|cu[aá]les|lista|muestra|quali|elenca|mostra|quais|liste|hangi|listele|göster|ποιες|ποιοι|ποια|δείξε)\b|ما\s+هي|اعرض|قائمة|أظهر", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex ListIntent();

    [GeneratedRegex(@"\b(?:files?|dateien|datei|fichiers?|archivos?|file|ficheiros?|arquivos?|dosya(?:lar)?|αρχεία|αρχείο)\b|ملف|ملفات", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex FileWords();

    [GeneratedRegex(@"\b(?:statistics|stats|overview\s+of\s+(?:the\s+)?project|project\s+size|statistik(?:en)?|statistiques|estad[ií]sticas|statistiche|estat[ií]sticas|istatistik(?:ler)?|στατιστικά)\b|إحصائيات|احصائيات", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex StatisticsIntent();

    [GeneratedRegex(@"(?:\b(?:which|what|list|my|all|see|show)\b[^.?!\n]{0,40}\bprojects?\b|\bprojects?\s+(?:do|have|can)\s+(?:i|you)\b|\b(?:welche|meine|alle|siehst)\b[^.?!\n]{0,40}\bprojekte?\b|\b(?:mes|quels|tous)\b[^.?!\n]{0,30}\bprojets\b|\b(?:mis|qu[eé]|todos)\b[^.?!\n]{0,30}\bproyectos\b|\b(?:miei|quali|tutti)\b[^.?!\n]{0,30}\bprogetti\b|\b(?:meus|quais|todos)\b[^.?!\n]{0,30}\bprojetos\b|\bprojelerim\b|\bhangi\s+projeler\b|τα\s+έργα\s+μου|ποια\s+έργα|مشاريعي|المشاريع|مشروعاتي)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex ProjectsIntent();

    [GeneratedRegex(@"\b(?:show|read|open|display|print|content|contents|view|zeig|zeige|lies|öffne|inhalt|montre|affiche|lis|ouvre|contenu|muestra|lee|abre|contenido|mostra|leggi|apri|contenuto|mostre|leia|abra|conteúdo|göster|oku|aç|içerik|δείξε|διάβασε|άνοιξε)\b|اعرض|اقرأ|افتح|محتوى", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex ReadIntent();

    [GeneratedRegex(@"\b(?:where|find|locate|search|which\s+file|wo|finde|suche|où|trouve|cherche|dónde|donde|busca|encuentra|dove|trova|cerca|onde|encontre|procure|nerede|bul|ara|πού|βρες)\b|أين|ابحث|جد", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex FindIntent();

    /// <summary>File names and relative paths with an extension (OrderService.cs, docs/setup.md).</summary>
    [GeneratedRegex(@"`?(?<![\w/.-])[\w.-]*(?:/[\w.-]+)*\.(?:cs|razor|cshtml|sql|md|markdown|txt|json|ya?ml|xml|ts|tsx|js|jsx|py|java|kt|go|rs|dart|html?|css|scss|csproj|sln|props|targets|sh|ps1|toml|ini|config|mmd|php|rb|swift|c|h|cpp|hpp)\b`?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex PathToken();

    /// <summary>Glob patterns (*.cs, src/**/Order*).</summary>
    [GeneratedRegex(@"(?<![\w*])(?:[\w.-]*/)*(?:\*\*/)?[\w.-]*\*[\w.*-]*(?![\w*])", RegexOptions.CultureInvariant, 200)]
    private static partial Regex GlobToken();

    [GeneratedRegex(@"[\p{L}\p{N}_.-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
