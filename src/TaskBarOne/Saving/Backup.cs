using System.Text.Json;
using System.Text.Json.Nodes;

namespace TaskBarOne.Saving;

/// <summary>Every choice in one file, to keep or to take to another computer: the settings and the pinned apps.</summary>
internal static class Backup
{
    private static readonly string[] Parts = ["settings.json", "pins.json"];
    private const string Mark = "TaskBarOne"; // tells our file from any other JSON, and says which version wrote it

    public static void Write(string folder, string version, string path)
    {
        var all = new JsonObject { [Mark] = version };
        foreach (var part in Parts)
        {
            string file = Path.Combine(folder, part);
            if (File.Exists(file)) all[part] = JsonNode.Parse(File.ReadAllText(file));
        }
        File.WriteAllText(path, all.ToJsonString(SavedFile.Json));
    }

    /// <summary>What a backup holds, or null when the file isn't one.</summary>
    public static Dictionary<string, JsonObject>? Read(string path)
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject all || !all.ContainsKey(Mark)) return null;
            var found = new Dictionary<string, JsonObject>();
            foreach (var part in Parts)
                if (all[part] is JsonObject content) found[part] = content;
            return found.Count > 0 ? found : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Puts the files in place. They're checked value by value when they're next read, like any saved file.</summary>
    public static void Restore(Dictionary<string, JsonObject> backup, string folder)
    {
        foreach (var (part, content) in backup) SavedFile.Write(Path.Combine(folder, part), content);
    }
}
