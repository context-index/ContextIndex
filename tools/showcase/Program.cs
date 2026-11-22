using System.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase
{
    // README showcase generator: see tools/showcase/README.md.
    //   dotnet run --project tools/showcase -c Release -- [--work <dir>] [--out <dir>] [--cache <dir>] [--reuse-data]
    //       [--steps dashboard,search,graph,developers,models,chat,arabic] [--compose-only] [--only hero,bento] [--hash-embeddings]
    public static class ShowcaseProgram
    {
        public static async Task Main(string[] args)
        {
            var options = ShowcaseOptions.Parse(args);
            var stopwatch = Stopwatch.StartNew();
            void Log(string message) => Console.WriteLine($"[{stopwatch.Elapsed:mm\\:ss}] {message}");

            Log($"Work directory: {options.WorkDirectory}");
            Directory.CreateDirectory(options.WorkDirectory);

            if (!options.ComposeOnly)
            {
                var dataDirectory = Path.Combine(options.WorkDirectory, "data");
                var reuse = options.ReuseData && Directory.Exists(dataDirectory);
                if (!reuse && Directory.Exists(dataDirectory)) DemoSeeder.DeleteDirectory(dataDirectory);

                await using var host = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), dataDirectory, services =>
                {
                    if (options.HashEmbeddings) services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
                    services.AddSingleton<IChatBackend, ShowcaseChatBackend>();
                });
                Log($"App running at {host.BaseUrl} (data: {dataDirectory})");
                if (!reuse) await new DemoSeeder(host, options, Log).SeedAsync();
                await ShowcaseChatBackend.EnableAsync(host);

                await new Capture(host, options, Log).RunAsync();
                Log("Stopping the app");
            }

            await new Composer(options, Log).RunAsync();
            Log("Done");
        }
    }

    public sealed record ShowcaseOptions
    {
        public required string RepositoryRoot { get; init; }
        public required string ToolDirectory { get; init; }
        public required string WorkDirectory { get; init; }
        public required string OutputDirectory { get; init; }
        public required string CacheDirectory { get; init; }
        public bool ReuseData { get; init; }
        public bool ComposeOnly { get; init; }
        public bool HashEmbeddings { get; init; }
        public string? Only { get; init; }
        /// <summary>Capture steps to run (dashboard, search, graph, developers, models, chat, arabic); null: all.</summary>
        public IReadOnlySet<string>? Steps { get; init; }

        public string CapturesDirectory => Path.Combine(WorkDirectory, "captures");

        public static ShowcaseOptions Parse(string[] args)
        {
            string? Value(string name)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            var tool = FindToolDirectory();
            var repo = Path.GetFullPath(Path.Combine(tool, "..", ".."));
            var work = Path.GetFullPath(Value("--work") ?? Path.Combine(repo, "artifacts", "showcase"));
            return new ShowcaseOptions
            {
                RepositoryRoot = repo,
                ToolDirectory = tool,
                WorkDirectory = work,
                OutputDirectory = Path.GetFullPath(Value("--out") ?? Path.Combine(repo, "docs", "images", "showcase")),
                // The embedding model download (135 MB) is kept between runs; the data directory is always fresh.
                CacheDirectory = Path.GetFullPath(Value("--cache") ?? Path.Combine(work, "cache")),
                ReuseData = args.Contains("--reuse-data"),
                ComposeOnly = args.Contains("--compose-only"),
                HashEmbeddings = args.Contains("--hash-embeddings"),
                Only = Value("--only"),
                Steps = Value("--steps")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(),
            };
        }

        private static string FindToolDirectory()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.Showcase.csproj"))) return dir.FullName;
                var nested = Path.Combine(dir.FullName, "tools", "showcase");
                if (File.Exists(Path.Combine(nested, "ContextIndex.Showcase.csproj"))) return nested;
            }
            throw new InvalidOperationException("tools/showcase not found above " + AppContext.BaseDirectory);
        }
    }
}
