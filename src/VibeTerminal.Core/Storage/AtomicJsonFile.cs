using System.Text.Encodings.Web;
using System.Text.Json;

namespace VibeTerminal.Core.Storage;

/// <summary>JSON file with atomic replace and a .bak copy of the previous version.</summary>
public static class AtomicJsonFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static T? Read<T>(string path)
    {
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try
            {
                if (!File.Exists(candidate)) continue;
                var value = JsonSerializer.Deserialize<T>(File.ReadAllText(candidate), Options);
                if (value != null) return value;
            }
            catch (JsonException) { }
            catch (IOException) { }
        }
        return default;
    }

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
        else File.Move(tmp, path);
    }
}
