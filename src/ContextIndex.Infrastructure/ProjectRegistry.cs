using System.Text.Json;
using System.Text.RegularExpressions;
namespace ContextIndex.Infrastructure;

public sealed record SourceFolder(string Id, string Path, string Kind = "documentation", bool Enabled = true);
public sealed record ManagedProject(string Id, string Name, List<SourceFolder> Folders,
    bool Enabled = true, List<string>? RelatedProjects = null);
public sealed record RegistrySettings(string IndexingMode = "manual", int IntervalMinutes = 5, bool IncludeCode = true);
public sealed record RegistryState(List<ManagedProject> Projects, RegistrySettings Settings);

/// <summary>Atomic JSON configuration storage. Never writes to source repositories.</summary>
public sealed class ProjectRegistry(string path)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public async Task<RegistryState> ReadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try { return await ReadCoreAsync(ct); }
        finally { gate.Release(); }
    }
    private async Task<RegistryState> ReadCoreAsync(CancellationToken ct)
    {
        if (!File.Exists(path)) return new RegistryState([], new RegistrySettings());
        await using var file = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<RegistryState>(file, JsonOptions, ct)
            ?? throw new InvalidDataException("Project registry is empty.");
    }
    public async Task<RegistryState> UpdateAsync(Func<RegistryState, RegistryState> update, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var state = update(await ReadCoreAsync(ct));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(state, JsonOptions), ct);
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return state;
        }
        finally { gate.Release(); }
    }
    public static string ValidateId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !Regex.IsMatch(id, "^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$"))
            throw new ArgumentException("IDs must be 1-64 characters: letters, digits, _ or -.");
        return id;
    }
    public static SourceFolder ValidateFolder(SourceFolder source)
    {
        ValidateId(source.Id);
        if (source.Kind is not ("documentation" or "code" or "mixed"))
            throw new ArgumentException("Folder type must be documentation, code or mixed.");
        if (string.IsNullOrWhiteSpace(source.Path)) throw new ArgumentException("Folder path is required.");
        var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(source.Path));
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(full);
        return source with { Path = full };
    }
    public static RegistrySettings ValidateSettings(RegistrySettings value)
    {
        if (value.IndexingMode is not ("manual" or "interval" or "immediate"))
            throw new ArgumentException("Invalid indexing mode.");
        if (value.IntervalMinutes is < 1 or > 1440) throw new ArgumentException("Interval must be 1-1440 minutes.");
        return value;
    }
}
