using System.Text.Json;
namespace ContextIndex.Infrastructure;

public sealed record StorageSelection(string Provider = "sqlite");
public static class StorageConfiguration
{
    public static StorageSelection Read(string dataFolder)
    {
        var file = Path.Combine(dataFolder, "storage.json");
        if (!File.Exists(file)) return new StorageSelection();
        var selected = JsonSerializer.Deserialize<StorageSelection>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Storage selection is empty");
        Validate(selected.Provider);
        return selected;
    }
    public static void Validate(string? provider)
    {
        if (provider is not ("sqlite" or "postgres"))
            throw new ArgumentException("Storage must be sqlite or postgres");
    }
    public static void Save(string dataFolder, string provider)
    {
        Validate(provider);
        Directory.CreateDirectory(dataFolder);
        var path = Path.Combine(dataFolder, "storage.json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new StorageSelection(provider),new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }
}
