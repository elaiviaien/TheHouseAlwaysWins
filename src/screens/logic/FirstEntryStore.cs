using System.Text.Json;

namespace House.Screens.Logic;

public sealed class FirstEntryStore
{
    private readonly string _path;
    public FirstEntryStore(string path) => _path = Path.GetFullPath(path);

    public bool Seen()
    {
        if (!File.Exists(_path)) return false;
        using var input = File.OpenRead(_path);
        using var json = JsonDocument.Parse(input);
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("First-entry state must be an object.");
        return json.RootElement.TryGetProperty("teaserSeen", out var seen) && seen.ValueKind == JsonValueKind.True;
    }

    public void MarkSeen()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, new { teaserSeen = true });
                output.Flush(true);
            }
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
