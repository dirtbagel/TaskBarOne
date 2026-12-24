using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TaskBarOne.Saving;

/// <summary>
/// Reads and writes the JSON files TaskBarOne keeps. Reading drops only the values that make no sense and keeps the
/// rest, so one bad value can't cost every setting. Before anything is dropped, the file is copied to
/// "name.damaged.json", because the next save writes over the original.
/// </summary>
internal static class SavedFile
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        // A list entry without its path or ID is a bad value, not an entry with nothing in it.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The file's contents, or null when there is no file or nothing in it could be read.</summary>
    /// <param name="cleaned">Something was left out, so the file is worth writing again.</param>
    public static T? Read<T>(string path, out bool cleaned) where T : class
    {
        cleaned = false;
        if (!File.Exists(path)) return null;

        var dropped = new List<string>();
        T? result = null;
        try
        {
            if (JsonNode.Parse(ReadText(path)) is JsonObject json)
            {
                foreach (string name in json.Select(kv => kv.Key).ToList())
                {
                    var property = typeof(T).GetProperty(name);
                    if (property is null || property.GetCustomAttribute<JsonIgnoreAttribute>() is not null)
                    {
                        json.Remove(name); // a setting that no longer exists: nothing worth keeping a copy for
                        cleaned = true;
                    }
                    else if (!KeepReadable(json[name], property.PropertyType, name, dropped))
                    {
                        json.Remove(name);
                    }
                }
                result = json.Deserialize<T>(Json);
            }
            else
            {
                dropped.Add("everything: it isn't a list of settings");
            }
        }
        catch (JsonException ex)
        {
            dropped.Add($"everything: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable just now (another program has it open), which says nothing about what's in it.
            Log.Error($"Couldn't open {Path.GetFileName(path)}", ex);
            KeepCopy(path);
            return null;
        }

        if (dropped.Count == 0) return result;
        cleaned = true;
        Log.Error($"{Path.GetFileName(path)} had values that can't be used; left out {string.Join("; ", dropped)}");
        KeepCopy(path);
        return result;
    }

    /// <summary>Written to a temporary file first, so a crash half-way can't leave a cut-off one.</summary>
    public static void Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't save {Path.GetFileName(path)}", ex);
        }
    }

    // Whether a value can be used. A list keeps its good entries and loses only the bad ones.
    private static bool KeepReadable(JsonNode? node, Type type, string name, List<string> dropped)
    {
        if (node is JsonArray list && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var entryType = type.GetGenericArguments()[0];
            for (int i = list.Count - 1; i >= 0; i--)
                if (!KeepReadable(list[i], entryType, $"{name}[{i}]", dropped)) list.RemoveAt(i);
            return true;
        }

        try
        {
            if (node?.Deserialize(type, Json) is { } value && (!type.IsEnum || Enum.IsDefined(type, value))) return true;
        }
        catch (JsonException) { }
        dropped.Add(name);
        return false;
    }

    // Another program (a backup, a virus scan) may hold the file for a moment, and giving up means starting from defaults.
    private static string ReadText(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static void KeepCopy(string path)
    {
        try
        {
            File.Copy(path, Path.ChangeExtension(path, ".damaged.json"), overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't keep a copy of {Path.GetFileName(path)}", ex);
        }
    }
}
