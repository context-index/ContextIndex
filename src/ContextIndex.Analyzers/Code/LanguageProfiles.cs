using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Code;

/// <summary>
/// Declaration and import patterns per language for the generic code analyzer. Patterns run line by line on text in which
/// comments and string contents are masked (<see cref="CodeScanner"/>), so they cannot match inside literals; imports run on
/// the comment-free text.
/// </summary>
internal static class LanguageProfiles
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);

    private static Regex X(string pattern, bool ignoreCase = false) =>
        new(pattern, RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | (ignoreCase ? RegexOptions.IgnoreCase : 0), Timeout);

    private static Regex M(string pattern, bool ignoreCase = false) =>
        new(pattern, RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Multiline | (ignoreCase ? RegexOptions.IgnoreCase : 0), Timeout);

    private static DeclarationRule R(string pattern, string kind, RuleScope scope = RuleScope.Any, bool ignoreCase = false) =>
        new(X(pattern, ignoreCase), kind, scope);

    private static HashSet<string> Words(params string[] words) => new(words, StringComparer.Ordinal);

    /// <summary>Declaration keyword → entity kind (for rules with kind <c>$kw</c>).</summary>
    public static readonly IReadOnlyDictionary<string, string> KeywordKinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["class"] = EntityKinds.Class, ["object"] = EntityKinds.Class, ["actor"] = EntityKinds.Class, ["record"] = EntityKinds.Record,
        ["interface"] = EntityKinds.Interface, ["protocol"] = EntityKinds.Interface, ["trait"] = EntityKinds.Interface,
        ["@interface"] = EntityKinds.Interface, ["fun interface"] = EntityKinds.Interface, ["service"] = EntityKinds.Interface,
        ["enum"] = EntityKinds.Enum, ["enum class"] = EntityKinds.Enum, ["enum struct"] = EntityKinds.Enum,
        ["struct"] = EntityKinds.Struct, ["union"] = EntityKinds.Struct, ["message"] = EntityKinds.Class,
        ["namespace"] = EntityKinds.Namespace, ["module"] = EntityKinds.Namespace, ["mod"] = EntityKinds.Namespace,
        ["package"] = EntityKinds.Namespace, ["extension"] = "extension", ["impl"] = "impl",
        ["type"] = EntityKinds.Class, ["input"] = EntityKinds.Class, ["scalar"] = Typedef, ["typealias"] = Typedef,
        ["mixin"] = EntityKinds.Mixin,
    };

    /// <summary>Kind of type aliases (keyed like types, as the Dart analyzer does).</summary>
    public const string Typedef = "typedef";

    private static readonly HashSet<string> CommonReserved = Words(
        "if", "else", "for", "foreach", "while", "do", "switch", "case", "default", "catch", "try", "finally", "return", "throw",
        "typeof", "sizeof", "await", "yield", "goto", "break", "continue", "using", "lock", "fixed", "checked", "unchecked",
        "func", "var", "let", "val", "const", "subscript", "elif", "except", "lambda", "unless", "until", "operator", "super",
        "this", "self", "function", "fn", "def", "class", "struct", "enum", "interface", "static", "public", "private",
        "protected");

    private static readonly Dictionary<string, LanguageProfile> Profiles = Build().ToDictionary(p => p.Id, StringComparer.Ordinal);

    public static LanguageProfile? For(string languageId) => Profiles.GetValueOrDefault(languageId);

    public static IReadOnlyCollection<string> Languages => Profiles.Keys;

    private static IEnumerable<LanguageProfile> Build()
    {
        var cLike = new SyntaxSpec
        {
            LineComments = ["//"], BlockComments = [("/*", "*/")], Quotes = ['"', '\''], CharLiterals = true,
        };

        // ── JavaScript / TypeScript (also the script blocks of Vue and Svelte components) ──
        const string Decorators = @"(?:@[\w$.]+(?:\([^)]*\))?\s*)*";
        var js = new SyntaxSpec
        {
            LineComments = ["//"], BlockComments = [("/*", "*/")], Quotes = ['"', '\''], MultilineQuotes = ['`'], RegexLiterals = true,
        };
        DeclarationRule[] jsRules =
        [
            R(@"^\s*" + Decorators + @"(?:export\s+)?(?:default\s+)?(?:declare\s+)?(?:abstract\s+)?(?:const\s+)?(?<kw>class|interface|enum|namespace|module)\s+(?<name>[A-Za-z_$][\w$.]*)(?<rest>.*)$", "$kw", RuleScope.TopLevel),
            R(@"^\s*(?:export\s+)?(?:declare\s+)?type\s+(?<name>[A-Za-z_$][\w$]*)\s*(?:<.*?>)?\s*=", Typedef, RuleScope.TopLevel),
            R(@"^\s*(?:export\s+)?(?:default\s+)?(?:declare\s+)?(?:async\s+)?function\s*\*?\s*(?<name>[A-Za-z_$][\w$]*)\s*(?:<.*?>)?\s*\(", "function", RuleScope.TopLevel),
            R(@"^\s*(?:export\s+)?(?:declare\s+)?(?:const|let|var)\s+(?<name>[A-Za-z_$][\w$]*)\s*(?::[^=]+)?=\s*(?:async\s+)?(?:function\b|(?:<[^>]*>\s*)?\([^)]*\)\s*(?::\s*[^=]+?)?\s*=>|\(\s*$|[A-Za-z_$][\w$]*\s*=>)", "function", RuleScope.TopLevel),
            R(@"^\s*" + Decorators + @"(?:(?:public|private|protected|static|readonly|abstract|override|async|declare|accessor|get|set)\s+)*\*?(?<name>#?[A-Za-z_$][\w$]*)\s*[?!]?\s*(?:<.*?>)?\s*\(", "function", RuleScope.Member),
            R(@"^\s*" + Decorators + @"(?:(?:public|private|protected|static|readonly|override)\s+)*(?<name>#?[A-Za-z_$][\w$]*)\s*(?::[^=]+)?=\s*(?:async\s+)?(?:\([^)]*\)|[A-Za-z_$][\w$]*)\s*(?::\s*[^=]+?)?\s*=>", "function", RuleScope.Member),
        ];
        ImportRule[] jsImports =
        [
            new(M(@"^[ \t]*import\s+(?:type\s+)?(?<names>[\w$*{}\s,]+?)\s+from\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.JavaScript),
            new(M(@"^[ \t]*import\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.JavaScript),
            new(M(@"^[ \t]*export\s+(?:type\s+)?(?:\*(?:\s+as\s+[\w$]+)?|\{[^}]*\})\s*from\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.JavaScript),
            new(M(@"\b(?:require|import)\s*\(\s*[""'](?<module>[^""'\n]+)[""']\s*\)"), ImportStyle.JavaScript),
        ];
        var jsReserved = Words([.. CommonReserved, "export", "import"]);
        string[] jsExtensions = [".js", ".jsx", ".ts", ".tsx", ".mjs", ".cjs", ".mts", ".cts", ".vue", ".svelte", ".d.ts"];
        foreach (var id in new[] { "typescript", "javascript", "vue", "svelte" })
        {
            yield return new LanguageProfile
            {
                Id = id, Syntax = js, Declarations = jsRules, Imports = jsImports, Reserved = jsReserved,
                ImportExtensions = jsExtensions, IndexFileStems = ["index"],
            };
        }

        // ── Python ──
        yield return new LanguageProfile
        {
            Id = "python",
            Syntax = new SyntaxSpec { LineComments = ["#"], StringBlocks = [("\"\"\"", "\"\"\""), ("'''", "'''")], Quotes = ['"', '\''] },
            Blocks = BlockStyle.Indentation,
            Declarations =
            [
                R(@"^\s*class\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", EntityKinds.Class),
                R(@"^\s*(?:async\s+)?def\s+(?<name>[A-Za-z_]\w*)\s*(?:\[[^\]]*\])?\s*\(", "function"),
            ],
            Imports =
            [
                new(M(@"^[ \t]*from\s+(?<module>\.+[\w.]*|[\w.]+)\s+import\s+(?<names>\([^)]*\)|[^\n;]+)"), ImportStyle.PythonFrom),
                new(M(@"^[ \t]*import\s+(?<names>[\w.]+(?:\s+as\s+\w+)?(?:[ \t]*,[ \t]*[\w.]+(?:\s+as\s+\w+)?)*)"), ImportStyle.PythonImport),
            ],
            Reserved = CommonReserved, ImportExtensions = [".py"], IndexFileStems = ["__init__"],
        };

        // ── JVM languages ──
        const string Annotations = @"(?:@[\w.]+(?:\([^)]*\))?\s+)*";
        const string JavaMods = @"(?:(?:public|protected|private|static|final|abstract|sealed|non-sealed|strictfp|synchronized|native|default|transient|volatile)\s+)*";
        var jvmImports = new ImportRule[] { new(M(@"^[ \t]*import\s+(?:static\s+)?(?<module>\w+(?:\.\w+)*(?:\.\*|\._|\.\{[^}\n]*\})?)(?:\s+as\s+\w+)?"), ImportStyle.JvmType) };
        var packageStatement = X(@"^\s*package\s+(?<name>[\w.]+)\s*;?\s*$");
        yield return new LanguageProfile
        {
            Id = "java", Syntax = cLike, NewlineEndsStatements = false, Prefix = SymbolPrefix.Namespace, EmitsLibrary = false,
            NamespaceStatement = packageStatement, Imports = jvmImports, Reserved = CommonReserved,
            Declarations =
            [
                R(@"^\s*" + Annotations + JavaMods + @"(?<kw>class|interface|enum|record|@interface)\s+(?<name>[A-Za-z_$][\w$]*)(?<rest>.*)$", "$kw"),
                R(@"^\s*" + Annotations + JavaMods + @"(?:<[^>]*>\s+)?(?<type>[A-Za-z_$][\w$.]*(?:\s*<[^;{}()]*>)?(?:\s*\[\s*\])*)\s+(?<name>[A-Za-z_$][\w$]*)\s*\(", "function", RuleScope.Member),
                new(X(@"^\s*" + Annotations + JavaMods + @"(?:<[^>]*>\s+)?(?<name>[A-Z][\w$]*)\s*\("), EntityKinds.Constructor, RuleScope.Member) { NameMustMatchContainer = true },
            ],
        };

        const string KotlinMods = @"(?<mods>(?:(?:public|private|internal|protected|open|abstract|sealed|data|inner|value|inline|expect|actual|final|override|enum|annotation|external)\s+)*)";
        const string KotlinFunMods = @"(?:(?:public|private|internal|protected|open|abstract|final|override|suspend|tailrec|operator|infix|inline|external|expect|actual)\s+)*";
        yield return new LanguageProfile
        {
            Id = "kotlin", Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], NestedBlockComments = true, StringBlocks = [("\"\"\"", "\"\"\"")], Quotes = ['"', '\''], CharLiterals = true },
            Prefix = SymbolPrefix.Namespace, EmitsLibrary = false, NamespaceStatement = packageStatement, Imports = jvmImports, Reserved = CommonReserved,
            Declarations =
            [
                R(@"^\s*" + Annotations + @"(?:(?:private|internal|public|protected)\s+)?companion\s+object\b", "companion", RuleScope.Member),
                R(@"^\s*" + Annotations + KotlinMods + @"(?<kw>fun\s+interface|class|interface|object)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw"),
                R(@"^\s*" + Annotations + @"(?:(?:public|private|internal|protected)\s+)?typealias\s+(?<name>[A-Za-z_]\w*)", Typedef),
                R(@"^\s*" + Annotations + KotlinFunMods + @"fun\s+(?:<[^>]*>\s*)?(?:(?<owner>[\w.]+(?:<[^>]*>)?)\.)?(?<name>[A-Za-z_]\w*|`[^`]+`)\s*\(", "function"),
                R(@"^\s*" + Annotations + @"(?:(?:public|private|internal|protected)\s+)?constructor\s*\(", EntityKinds.Constructor, RuleScope.Member),
            ],
        };

        yield return new LanguageProfile
        {
            Id = "scala", Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], NestedBlockComments = true, StringBlocks = [("\"\"\"", "\"\"\"")], Quotes = ['"', '\''], CharLiterals = true },
            Prefix = SymbolPrefix.Namespace, EmitsLibrary = false, NamespaceStatement = packageStatement, Imports = jvmImports, Reserved = CommonReserved,
            Declarations =
            [
                R(@"^\s*" + Annotations + @"(?<mods>(?:(?:private|protected|final|sealed|abstract|implicit|lazy|override|case|open|transparent|inline)(?:\[[\w.]+\])?\s+)*)(?<kw>class|trait|object|enum)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw"),
                R(@"^\s*(?:(?:private|protected|override|opaque)(?:\[[\w.]+\])?\s+)*type\s+(?<name>[A-Za-z_]\w*)", Typedef),
                R(@"^\s*" + Annotations + @"(?:(?:private|protected|final|override|implicit|inline|transparent|abstract|lazy)(?:\[[\w.]+\])?\s+)*def\s+(?<name>[A-Za-z_$][\w$]*|[^\s\[(:]+)", "function"),
            ],
        };

        yield return new LanguageProfile
        {
            Id = "groovy", Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], StringBlocks = [("\"\"\"", "\"\"\""), ("'''", "'''")], Quotes = ['"', '\''] },
            Prefix = SymbolPrefix.Namespace, EmitsLibrary = false, NamespaceStatement = packageStatement, Imports = jvmImports, Reserved = CommonReserved,
            Declarations =
            [
                R(@"^\s*" + Annotations + JavaMods + @"(?<kw>class|interface|trait|enum)\s+(?<name>[A-Za-z_$][\w$]*)(?<rest>.*)$", "$kw"),
                R(@"^\s*" + Annotations + JavaMods + @"(?<type>def|void|[A-Za-z_$][\w$.]*(?:<[^;{}()]*>)?)\s+(?<name>[A-Za-z_$][\w$]*)\s*\(", "function"),
                R(@"^(?<name>[A-Za-z_]\w*)\s*(?:\([^)]*\))?\s*\{\s*$", "block", RuleScope.TopLevel),
            ],
        };

        // ── Go ──
        yield return new LanguageProfile
        {
            Id = "go",
            Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], Quotes = ['"', '\''], MultilineQuotes = ['`'], CharLiterals = true },
            ModuleIsDirectory = true, Reserved = CommonReserved,
            Declarations =
            [
                R(@"^func\s+(?:\(\s*(?:[A-Za-z_]\w*\s+)?\*?\s*(?<owner>[A-Za-z_]\w*)(?:\[[^\]]*\])?\s*\)\s*)?(?<name>[A-Za-z_]\w*)\s*(?:\[[^\]]*\])?\s*\(", "function", RuleScope.TopLevel),
                R(@"^\s*(?:type\s+)?(?<name>[A-Za-z_]\w*)(?:\[[^\]]*\])?\s+(?<kw>struct|interface)\s*\{", "$kw", RuleScope.TopLevel),
                R(@"^type\s+(?<name>[A-Za-z_]\w*)(?:\[[^\]]*\])?\s+=?\s*[\w*\[\].]", Typedef, RuleScope.TopLevel),
            ],
            Imports =
            [
                new(M(@"^[ \t]*import\s+(?:[\w.]+\s+)?""(?<module>[^""\n]+)"""), ImportStyle.Go),
                new(new Regex(@"^[ \t]*import\s*\((?<block>[^)]*)\)", RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, Timeout), ImportStyle.Go),
            ],
        };

        // ── Rust ──
        const string RustVis = @"(?:pub(?:\s*\([^)]*\))?\s+)?";
        yield return new LanguageProfile
        {
            Id = "rust",
            Syntax = new SyntaxSpec
            {
                LineComments = ["//"], BlockComments = [("/*", "*/")], NestedBlockComments = true,
                StringBlocks = [("r###\"", "\"###"), ("r##\"", "\"##"), ("r#\"", "\"#")], Quotes = ['"', '\''], CharLiterals = true,
            },
            ModuleRoots = ["src"], IndexFileStems = ["mod"], Reserved = CommonReserved, ImportExtensions = [".rs"],
            Declarations =
            [
                R(@"^\s*(?:unsafe\s+)?impl\b\s*(?:<.*?>)?\s*(?:(?<trait>!?[A-Za-z_][\w:]*)(?:<.*?>)?\s+for\s+)?(?<name>[A-Za-z_][\w:]*)", "impl"),
                R(@"^\s*" + RustVis + @"(?:unsafe\s+)?(?<kw>struct|enum|union|trait)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw"),
                R(@"^\s*" + RustVis + @"type\s+(?<name>[A-Za-z_]\w*)", Typedef),
                R(@"^\s*" + RustVis + @"mod\s+(?<name>[A-Za-z_]\w*)\s*\{", EntityKinds.Namespace, RuleScope.TopLevel),
                R(@"^\s*" + RustVis + @"(?:(?:default|const|async|unsafe|extern(?:\s+""[^""]*"")?)\s+)*fn\s+(?<name>[A-Za-z_]\w*)", "function"),
                new(X(@"^\s*(?:#\[macro_export\]\s*)?macro_rules!\s*(?<name>[A-Za-z_]\w*)"), "function", RuleScope.TopLevel) { Declaration = "macro" },
            ],
            Imports =
            [
                new(M(@"^[ \t]*(?:pub(?:\([^)]*\))?\s+)?use\s+(?<module>[^;]+);"), ImportStyle.Rust),
                new(M(@"^[ \t]*(?:pub(?:\([^)]*\))?\s+)?mod\s+(?<module>[A-Za-z_]\w*)\s*;"), ImportStyle.RustModule),
                new(M(@"^[ \t]*extern\s+crate\s+(?<module>[A-Za-z_]\w*)"), ImportStyle.Rust),
            ],
        };

        // ── PHP ──
        yield return new LanguageProfile
        {
            Id = "php",
            Syntax = new SyntaxSpec { LineComments = ["//", "#"], HashBracketIsAttribute = true, BlockComments = [("/*", "*/")], Quotes = ['"', '\''], Heredocs = true },
            Prefix = SymbolPrefix.Namespace, NamespaceStatement = X(@"^\s*namespace\s+(?<name>[\w\\]+)\s*[;{]"), NameSeparators = ["\\"],
            Reserved = CommonReserved, ImportExtensions = [".php"],
            Declarations =
            [
                R(@"^\s*(?:#\[.*\]\s*)*(?:(?:abstract|final|readonly)\s+)*(?<kw>class|interface|trait|enum)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw"),
                R(@"^\s*(?:#\[.*\]\s*)*(?:(?:abstract|final|public|private|protected|static)\s+)*function\s+&?(?<name>[A-Za-z_]\w*)\s*\(", "function"),
            ],
            Imports =
            [
                new(M(@"^[ \t]*use\s+(?:function\s+|const\s+)?(?<module>[\w\\]+(?:\\?\{[^}]*\})?)(?:\s+as\s+\w+)?\s*;"), ImportStyle.PhpUse),
                new(M(@"\b(?:require|include)(?:_once)?\s*\(?\s*(?:__DIR__\s*\.\s*)?[""'](?<module>[^""'\n]+)[""']"), ImportStyle.PhpInclude),
            ],
        };

        // ── Ruby ──
        yield return new LanguageProfile
        {
            Id = "ruby",
            Syntax = new SyntaxSpec { LineComments = ["#"], BlockComments = [("=begin", "=end")], BlockCommentsAtLineStart = true, Quotes = ['"', '\''], Heredocs = true },
            Blocks = BlockStyle.KeywordEnd, RubyKeywordRules = true, Prefix = SymbolPrefix.Global, NameSeparators = ["::"],
            OpenKeywords = ["class", "module", "def", "do", "begin", "case", "if", "unless", "while", "until", "for"], CloseKeywords = ["end"],
            Reserved = CommonReserved, ImportExtensions = [".rb"], ModuleRoots = ["lib"],
            Declarations =
            [
                R(@"^\s*(?<kw>class|module)\s+(?<name>[A-Z][\w:]*)(?:\s*<\s*(?<bases>[A-Z][\w:]*))?", "$kw"),
                R(@"^\s*def\s+(?:(?<owner>self|[A-Z]\w*)\.)?(?<name>[A-Za-z_]\w*[?!=]?|\[\]=?|[+\-*/%<>=!~^&|]+)", "function"),
            ],
            Imports =
            [
                new(M(@"^[ \t]*require_relative\s*\(?\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.RubyRequireRelative),
                new(M(@"^[ \t]*(?:require|load)\s*\(?\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.RubyRequire),
            ],
        };

        // ── Swift ──
        const string SwiftMods = @"(?:(?:@\w+(?:\([^)]*\))?|public|private|fileprivate|internal|open|final|static|class|override|mutating|nonmutating|convenience|required|lazy|dynamic|indirect|nonisolated|package|distributed)\s+)*";
        yield return new LanguageProfile
        {
            Id = "swift",
            Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], NestedBlockComments = true, StringBlocks = [("\"\"\"", "\"\"\"")], Quotes = ['"'] },
            Prefix = SymbolPrefix.Global, EmitsLibrary = false, Reserved = Words([.. CommonReserved, "deinit"]),
            Declarations =
            [
                R(@"^\s*" + SwiftMods + @"(?<kw>class|struct|enum|protocol|actor|extension)\s+(?<name>[A-Za-z_][\w.]*)(?<rest>.*)$", "$kw"),
                R(@"^\s*" + SwiftMods + @"typealias\s+(?<name>[A-Za-z_]\w*)", Typedef),
                R(@"^\s*" + SwiftMods + @"func\s+(?<name>[A-Za-z_]\w*|[^\s(<]+)", "function"),
                new(X(@"^\s*" + SwiftMods + @"(?<name>init)[?!]?\s*[(<]"), EntityKinds.Constructor, RuleScope.Member),
            ],
            Imports = [new(M(@"^[ \t]*(?:@\w+\s+)*import\s+(?:(?:struct|class|enum|protocol|typealias|func|var|let)\s+)?(?<module>[\w.]+)"), ImportStyle.Swift)],
        };

        // ── C / C++ ──
        const string CppPrefix = @"^\s*(?:template\s*<.*>\s*)?(?:(?:static|inline|extern|virtual|constexpr|consteval|constinit|explicit|friend|[A-Z][A-Z0-9_]*_(?:API|EXPORT|EXTERN)|__declspec\([^)]*\)|__attribute__\(\([^)]*\)\))\s+)*";
        const string CppType = @"(?<type>(?:(?:const|unsigned|signed|struct|enum|union|typename|long|short)\s+)*[A-Za-z_][\w:]*(?:\s*<[^;{}()]*>)?(?:\s*(?:\*|&|\bconst\b))*)";
        var cReserved = Words([.. CommonReserved, "typedef", "co_return", "co_await", "co_yield", "static_assert", "decltype", "alignof"]);
        cReserved.Remove("operator");
        DeclarationRule[] cRules =
        [
            R(@"^\s*(?:inline\s+)?namespace\s+(?<name>[A-Za-z_][\w:]*)\s*\{", EntityKinds.Namespace, RuleScope.TopLevel),
            new(X(@"^\s*typedef\s+(?<kw>struct|union|enum)\s*(?:[A-Za-z_]\w*\s*)?\{"), "$kw", RuleScope.TopLevel) { NameFromClosingLine = true },
            R(@"^\s*(?:template\s*<.*>\s*)?(?:typedef\s+)?(?<kw>class|struct|union|enum\s+class|enum\s+struct|enum)\s+(?:(?:[A-Z][A-Z0-9_]*_(?:API|EXPORT)|alignas\([^)]*\)|__declspec\([^)]*\))\s+)?(?<name>[A-Za-z_]\w*)\s*(?:final\s*)?(?<rest>(?::(?!:)[^;{]*)?(?:\{.*|$))", "$kw"),
            R(@"^\s*(?:typedef\s+.*?\b(?<name>[A-Za-z_]\w*)\s*;|using\s+(?<name>[A-Za-z_]\w*)\s*=)", Typedef),
            R(CppPrefix + CppType + @"\s+(?:[*&]+\s*)?(?:(?<owner>[A-Za-z_]\w*(?:<[^;{}()]*>)?(?:::[A-Za-z_]\w*)*)::)?(?<name>~?[A-Za-z_]\w*|operator\s*(?:\(\)|[^\s(]+))\s*\(", "function"),
            new(X(@"^\s*(?:inline\s+)?(?<owner>[A-Za-z_]\w*(?:::[A-Za-z_]\w*)*)::(?<name>~?[A-Za-z_]\w*)\s*\("), "function", RuleScope.TopLevel) { RequireBody = true },
            new(X(@"^\s*(?:(?:explicit|inline|constexpr|virtual)\s+)*(?<name>~?[A-Za-z_]\w*)\s*\("), EntityKinds.Constructor, RuleScope.Member) { NameMustMatchContainer = true },
            new(X(@"^(?<name>[A-Za-z_]\w*)\s*\([^;]*$"), "function", RuleScope.TopLevel) { RequireBody = true },
        ];
        ImportRule[] cImports = [new(M(@"^[ \t]*#[ \t]*include\s*(?:""(?<local>[^""\n]+)""|<(?<system>[^>\n]+)>)"), ImportStyle.CInclude)];
        foreach (var id in new[] { "c", "cpp" })
        {
            yield return new LanguageProfile
            {
                Id = id,
                Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], StringBlocks = [("R\"(", ")\"")], Quotes = ['"', '\''], CharLiterals = true },
                NewlineEndsStatements = false, Prefix = SymbolPrefix.Global, ModuleKeepsExtension = true, NameSeparators = ["::"],
                Declarations = cRules, Imports = cImports, Reserved = cReserved,
            };
        }

        // ── C# scripts (.csx; .cs files are analyzed by Roslyn) ──
        const string CsMods = @"(?:(?:public|protected|private|internal|static|sealed|abstract|virtual|override|readonly|partial|async|unsafe|extern|new|required|file)\s+)*";
        yield return new LanguageProfile
        {
            Id = "csharp-script",
            Syntax = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], StringBlocks = [("\"\"\"", "\"\"\"")], Quotes = ['"', '\''], CharLiterals = true },
            NewlineEndsStatements = false, Prefix = SymbolPrefix.Namespace, NamespaceStatement = X(@"^\s*namespace\s+(?<name>[\w.]+)\s*;"),
            EmitsLibrary = true, Reserved = CommonReserved, ImportExtensions = [".csx"],
            Declarations =
            [
                R(@"^\s*(?:\[[^\]]*\]\s*)*" + CsMods + @"(?<kw>class|interface|struct|enum|record(?:\s+struct|\s+class)?)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw"),
                R(@"^\s*namespace\s+(?<name>[\w.]+)\s*\{", EntityKinds.Namespace, RuleScope.TopLevel),
                R(@"^\s*(?:\[[^\]]*\]\s*)*" + CsMods + @"(?<type>[A-Za-z_][\w.]*(?:<[^;{}()]*>)?\??(?:\[\])*)\s+(?<name>[A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*\(", "function"),
                new(X(@"^\s*(?:\[[^\]]*\]\s*)*" + CsMods + @"(?<name>[A-Z]\w*)\s*\("), EntityKinds.Constructor, RuleScope.Member) { NameMustMatchContainer = true },
            ],
            Imports =
            [
                new(M(@"^[ \t]*#load\s+""(?<module>[^""\n]+)"""), ImportStyle.CSharpLoad),
                new(M(@"^[ \t]*#r\s+""(?<module>[^""\n]+)"""), ImportStyle.NuGetReference),
                new(M(@"^[ \t]*(?:global\s+)?using\s+(?:static\s+)?(?<module>[A-Za-z_][\w.]*)\s*;"), ImportStyle.CSharpUsing),
            ],
        };

        // ── Shell ──
        yield return new LanguageProfile
        {
            Id = "shell",
            Syntax = new SyntaxSpec { LineComments = ["#"], HashCommentNeedsSpace = true, Quotes = ['"', '\''], RawQuotes = ['\''], Heredocs = true },
            Reserved = CommonReserved, ImportExtensions = [".sh", ".bash", ".zsh"],
            Declarations =
            [
                R(@"^\s*(?:function\s+)?(?<name>[A-Za-z_][\w:.\-]*)\s*\(\s*\)", "function", RuleScope.TopLevel),
                R(@"^\s*function\s+(?<name>[A-Za-z_][\w:.\-]*)\s*(?:\{|$)", "function", RuleScope.TopLevel),
            ],
            Imports = [new(M(@"^[ \t]*(?:source|\.)[ \t]+[""']?(?<module>[^\s""';|&]+)"), ImportStyle.RelativePath)],
        };

        // ── PowerShell ──
        yield return new LanguageProfile
        {
            Id = "powershell",
            Syntax = new SyntaxSpec
            {
                LineComments = ["#"], BlockComments = [("<#", "#>")], StringBlocks = [("@\"", "\"@"), ("@'", "'@")],
                Quotes = ['"', '\''], RawQuotes = ['\''], Escape = '`',
            },
            Reserved = Words([.. CommonReserved, "param", "begin", "process", "end", "filter", "trap", "data"]), ImportExtensions = [".ps1", ".psm1"],
            Declarations =
            [
                R(@"^\s*(?:function|filter|workflow)\s+(?:(?:global|script|local|private):)?(?<name>[A-Za-z_][\w\-.]*)", "function", ignoreCase: true),
                R(@"^\s*class\s+(?<name>[A-Za-z_]\w*)(?:\s*:\s*(?<bases>[\w.,\s]+?))?\s*(?:\{|$)", EntityKinds.Class, RuleScope.TopLevel, ignoreCase: true),
                R(@"^\s*enum\s+(?<name>[A-Za-z_]\w*)", EntityKinds.Enum, RuleScope.TopLevel, ignoreCase: true),
                R(@"^\s*(?:(?:hidden|static)\s+)*(?:\[[\w.\[\],\s]+\]\s*)?(?<name>[A-Za-z_]\w*)\s*\([^)]*\)\s*(?::\s*base\s*\([^)]*\)\s*)?\{?\s*$", "function", RuleScope.Member, ignoreCase: true),
            ],
            Imports =
            [
                new(M(@"^[ \t]*\.[ \t]+[""']?(?<module>[^\s""']+\.ps1)", ignoreCase: true), ImportStyle.RelativePath),
                new(M(@"^[ \t]*(?:Import-Module|using\s+module)[ \t]+(?:-Name[ \t]+)?[""']?(?<module>[^\s""';]+)", ignoreCase: true), ImportStyle.RelativePath),
            ],
        };

        // ── Lua ──
        yield return new LanguageProfile
        {
            Id = "lua",
            Syntax = new SyntaxSpec { LineComments = ["--"], BlockComments = [("--[==[", "]==]"), ("--[=[", "]=]"), ("--[[", "]]")], StringBlocks = [("[[", "]]"), ("[=[", "]=]")], Quotes = ['"', '\''] },
            Blocks = BlockStyle.KeywordEnd, OpenKeywords = ["function", "do", "if", "repeat"], CloseKeywords = ["end", "until"],
            Reserved = CommonReserved, ImportExtensions = [".lua"], IndexFileStems = ["init"],
            Declarations =
            [
                R(@"^\s*(?:local\s+)?function\s+(?:(?<owner>[A-Za-z_][\w.]*)[.:])?(?<name>[A-Za-z_]\w*)\s*\(", "function"),
                R(@"^\s*(?:local\s+)?(?:(?<owner>[A-Za-z_][\w.]*)\.)?(?<name>[A-Za-z_]\w*)\s*=\s*function\s*\(", "function"),
            ],
            Imports = [new(M(@"\brequire\s*\(?\s*[""'](?<module>[^""'\n]+)[""']"), ImportStyle.DottedModule)],
        };

        // ── Perl ──
        yield return new LanguageProfile
        {
            Id = "perl",
            Syntax = new SyntaxSpec
            {
                LineComments = ["#"], BlockComments = [("=pod", "=cut"), ("=head1", "=cut"), ("=head2", "=cut"), ("=over", "=cut"), ("=item", "=cut"), ("=begin", "=cut")],
                BlockCommentsAtLineStart = true, Quotes = ['"', '\''], Heredocs = true,
            },
            Prefix = SymbolPrefix.Namespace, NamespaceStatement = X(@"^\s*package\s+(?<name>[A-Za-z_][\w:]*)\s*[;{]"), NameSeparators = ["::"],
            ModuleRoots = ["lib"], Reserved = CommonReserved, ImportExtensions = [".pm", ".pl"],
            Declarations = [R(@"^\s*sub\s+(?<name>[A-Za-z_][\w:]*)", "function")],
            Imports = [new(M(@"^[ \t]*(?:use|require)\s+(?<module>[A-Za-z_][\w:]*)"), ImportStyle.PerlUse)],
        };

        // ── Protocol Buffers, GraphQL, Terraform ──
        yield return new LanguageProfile
        {
            Id = "proto", Syntax = cLike, NewlineEndsStatements = false, Prefix = SymbolPrefix.Namespace, NamespaceStatement = packageStatement,
            Reserved = CommonReserved, ImportExtensions = [".proto"],
            Declarations =
            [
                R(@"^\s*(?<kw>message|enum|service)\s+(?<name>[A-Za-z_]\w*)", "$kw"),
                R(@"^\s*rpc\s+(?<name>[A-Za-z_]\w*)\s*\(", "function", RuleScope.Member),
            ],
            Imports = [new(M(@"^[ \t]*import\s+(?:public\s+|weak\s+)?""(?<module>[^""\n]+)""\s*;"), ImportStyle.ProtoImport)],
        };

        yield return new LanguageProfile
        {
            Id = "graphql",
            Syntax = new SyntaxSpec { LineComments = ["#"], StringBlocks = [("\"\"\"", "\"\"\"")], Quotes = ['"'] },
            Prefix = SymbolPrefix.Global, EmitsLibrary = false, Reserved = CommonReserved,
            Declarations = [R(@"^\s*(?:extend\s+)?(?<kw>type|interface|enum|input|union|scalar)\s+(?<name>[A-Za-z_]\w*)(?<rest>.*)$", "$kw", RuleScope.TopLevel)],
        };

        yield return new LanguageProfile
        {
            Id = "terraform",
            Syntax = new SyntaxSpec { LineComments = ["#", "//"], BlockComments = [("/*", "*/")], Quotes = ['"'] },
            Reserved = [],
            Declarations = [R(@"^(?<name>resource|data|module|variable|output|provider|locals|terraform|moved|import|check)\b.*\{\s*$", "block", RuleScope.TopLevel)],
        };

        // ── Build files ──
        yield return new LanguageProfile
        {
            Id = "dockerfile",
            Syntax = new SyntaxSpec { LineComments = ["#"], Quotes = [] },
            EmitsLibrary = false, Reserved = [],
            Declarations = [new(X(@"^\s*FROM\s+(?:--platform=\S+\s+)?(?<name>\S+)(?:\s+AS\s+(?<alias>\S+))?", ignoreCase: true), "block", RuleScope.TopLevel) { EndAtNextMatch = true }],
            Imports = [new(M(@"^[ \t]*FROM\s+(?:--platform=\S+\s+)?(?<module>\S+)(?:[ \t]+AS[ \t]+(?<names>\S+))?", ignoreCase: true), ImportStyle.DockerFrom)],
        };

        yield return new LanguageProfile
        {
            Id = "makefile",
            Syntax = new SyntaxSpec { LineComments = ["#"], Quotes = [] },
            Reserved = [], ImportExtensions = [".mk"],
            Declarations = [new(X(@"^(?<name>[A-Za-z0-9_][\w./%$(){}\-]*(?:[ \t]+[A-Za-z0-9_][\w./%$(){}\-]*)*)[ \t]*::?(?![=:])"), "function", RuleScope.TopLevel) { EndAtNextMatch = true, Declaration = "target" }],
            Imports = [new(M(@"^[ \t]*-?include[ \t]+(?<module>[^\s#]+)"), ImportStyle.RelativePath)],
        };

        yield return new LanguageProfile
        {
            Id = "cmake",
            Syntax = new SyntaxSpec { LineComments = ["#"], BlockComments = [("#[[", "]]")], Quotes = ['"'] },
            Blocks = BlockStyle.KeywordEnd, OpenKeywords = ["function", "macro"], CloseKeywords = ["endfunction", "endmacro"],
            Reserved = [], ImportExtensions = [".cmake"],
            Declarations =
            [
                R(@"^\s*(?:function|macro)\s*\(\s*(?<name>[A-Za-z_][\w.\-]*)", "function", RuleScope.TopLevel, ignoreCase: true),
            ],
            Imports = [new(M(@"^[ \t]*include\s*\(\s*(?<module>[\w./\-]+)", ignoreCase: true), ImportStyle.RelativePath)],
        };

        yield return new LanguageProfile
        {
            Id = "batch",
            Syntax = new SyntaxSpec { LineComments = ["::"], Quotes = [] },
            EmitsLibrary = false, Reserved = [],
            Declarations = [new(X(@"^:(?<name>[A-Za-z_][\w\-]*)\s*$"), "block", RuleScope.TopLevel) { EndAtNextMatch = true }],
        };
    }
}
