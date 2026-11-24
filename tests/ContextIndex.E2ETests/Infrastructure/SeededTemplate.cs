using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Data.Sqlite;

[assembly: AssemblyFixture(typeof(SeededTemplate.Cleanup))]

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// The seeding of <see cref="SeededServerFixture"/> (users, the example projects <c>shop</c> and <c>legacy</c> and their indexes), done once
/// per test run in a temporary root of its own; every seeded fixture starts on a copy of it instead of indexing the examples again (about
/// 28 s per fixture on the 2-vCPU Windows runner, with about 30 seeded fixtures per run). The template is built on first use (one build per
/// process, shared by fixtures that start in parallel) and deleted when the test run ends.
/// <para>
/// A copy is the template's root (management database, project databases, logs and the copied example sources) with what is per
/// installation made new: the Data Protection key ring and the OAuth keys are left out (the host creates new ones; the seeding stores
/// nothing they protect), the installation id (part of generated project database names) is replaced, lock files are left out, and the
/// absolute paths of the template root stored in the management database (the source folders) point to the copy's root.
/// </para>
/// </summary>
public sealed class SeededTemplate
{
    private const string InstallationIdKey = "storage.installation-id";
    private static readonly Lazy<Task<SeededTemplate?>> Instance = new(() => Task.Run(BuildAsync));

    private SeededTemplate(string root, Guid shopRunId)
    {
        Root = root;
        ShopRunId = shopRunId;
    }

    /// <summary>Root of the template (<c>data</c> and <c>sources</c> below it), never used by a running server.</summary>
    public string Root { get; }

    /// <summary>The indexing run of project <c>shop</c>.</summary>
    public Guid ShopRunId { get; }

    /// <summary>
    /// Whether a server with these options can start on a copy: a new SQLite installation with the administrator and the test embeddings,
    /// and no configuration that changes what the seeding stores (database, project storage, embeddings, models, plugins, source policy).
    /// Services a fixture adds must not change it either.
    /// </summary>
    public static bool Fits(AppServerOptions options) =>
        options is { DataDirectory: null, SeedAdministrator: true, HashEmbeddings: true }
        && !options.Settings.Keys.Any(key => SeedingSections.Any(section => key.StartsWith(section, StringComparison.OrdinalIgnoreCase)));

    private static readonly string[] SeedingSections =
    [
        "ContextIndex:Database", "ContextIndex:Storage", "ContextIndex:Embeddings", "ContextIndex:Models", "ContextIndex:Plugins",
        "ContextIndex:AllowedSourceRoots", "ContextIndex:Git", "ContextIndex:DataProtection", "ContextIndex:DataDirectory",
    ];

    /// <summary>The template, built on first use; null when this environment does not store the installation in SQLite files.</summary>
    public static Task<SeededTemplate?> GetAsync() => Instance.Value;

    private static async Task<SeededTemplate?> BuildAsync()
    {
        var server = await AppServer.StartAsync();
        try
        {
            var shopRun = await SeededServerFixture.SeedExamplesAsync(server);
            await server.StopAsync();
            if (!File.Exists(Path.Combine(server.DataDirectory, "contextindex.db")))
            {
                await server.DisposeAsync();
                return null;
            }
            return new SeededTemplate(server.Root, shopRun.Id);
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    /// <summary>Copies the template into a new server root (which must not exist yet) and makes the copy an installation of its own.</summary>
    public void CopyTo(string root)
    {
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Root, file);
            if (Skipped(relative)) continue;
            var target = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
            // Unchanged sources stay unchanged for an incremental re-index.
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
        }
        Rebase(Path.Combine(root, "data", "contextindex.db"), root);
    }

    /// <summary>The key ring and OAuth keys (per installation) and lock files (held by a running process) are not copied.</summary>
    private static bool Skipped(string relative)
    {
        var parts = relative.Split(Path.DirectorySeparatorChar);
        return parts is ["data", "keys" or "locks", ..] || relative.EndsWith(".lock", StringComparison.Ordinal);
    }

    /// <summary>
    /// Replaces the template root with the copy's root in every text column of the management database (as stored and JSON-escaped), checks
    /// that every source folder lies in the copy, and gives the copy a new installation id.
    /// </summary>
    private void Rebase(string database, string root)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var replacements = new[] { (Root, root), (Escaped(Root), Escaped(root)) }.Distinct().ToList();
        foreach (var (table, column) in TextColumns(connection))
            foreach (var (from, to) in replacements)
                Execute(connection, $"UPDATE \"{table}\" SET \"{column}\" = replace(\"{column}\", $from, $to) WHERE instr(\"{column}\", $from) > 0",
                    ("$from", from), ("$to", to));
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT count(*) FROM ci_source_folders WHERE substr(\"Path\", 1, length($root)) <> $root";
            check.Parameters.AddWithValue("$root", root);
            if (Convert.ToInt64(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 0)
                throw new InvalidOperationException($"A source folder of the seeded template is not below the template root {Root}.");
        }
        Execute(connection, "UPDATE ci_settings SET \"Value\" = $id WHERE \"Key\" = $key",
            ("$id", Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))), ("$key", InstallationIdKey));
        transaction.Commit();
    }

    private static string Escaped(string value) => JsonSerializer.Serialize(value)[1..^1];

    /// <summary>Text columns of the ordinary tables (virtual tables such as full-text indexes and SQLite's own tables excluded).</summary>
    private static List<(string Table, string Column)> TextColumns(SqliteConnection connection)
    {
        var columns = new List<(string, string)>();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT m.name, c.name FROM sqlite_master m JOIN pragma_table_info(m.name) c
            WHERE m.type = 'table' AND m.name NOT LIKE 'sqlite\_%' ESCAPE '\' AND m.sql NOT LIKE 'CREATE VIRTUAL TABLE%' AND upper(c.type) = 'TEXT'
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read()) columns.Add((reader.GetString(0), reader.GetString(1)));
        return columns;
    }

    private static void Execute(SqliteConnection connection, string sql, params (string Name, string Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    /// <summary>Deletes the template at the end of the test run (when one was built).</summary>
    public sealed class Cleanup : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (!Instance.IsValueCreated) return;
            SeededTemplate? template;
            try
            {
                template = await Instance.Value;
            }
            catch (Exception)
            {
                return; // The failed build removed its root.
            }
            if (template is null) return;
            for (var attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    if (Directory.Exists(template.Root)) Directory.Delete(template.Root, true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(300);
                }
            }
        }
    }
}
