using System.Text.Json;

namespace House.Screens.Logic;

public sealed class SettingsStore
{
    private readonly string _path;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public SettingsStore(string path) => _path = Path.GetFullPath(path);

    public PlayerSettings? Load(SettingsConfig config)
    {
        if (!File.Exists(_path))
            return null;
        using var input = File.OpenRead(_path);
        PlayerSettings value = JsonSerializer.Deserialize<PlayerSettings>(input, Options)
            ?? throw new InvalidDataException("Empty settings.");
        value.Validate(config);
        return value;
    }

    public void Write(PlayerSettings value, SettingsConfig config)
    {
        value.Validate(config);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, value, Options);
                output.Flush(true);
            }
            File.Move(temporary, _path, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
