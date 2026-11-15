using System.Text.Json;

namespace House.Screens.Logic;

public sealed class OperationHintMemory
{
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal) { "blackjack", "roulette", "dice" };
    private readonly HashSet<string> _read;
    public OperationHintMemory(IEnumerable<string>? read = null)
    {
        string[] values = read?.ToArray() ?? Array.Empty<string>();
        if (values.Any(value => value is null || !Known.Contains(value)) || values.Distinct(StringComparer.Ordinal).Count() != values.Length)
            throw new InvalidDataException("Invalid operation hint memory.");
        _read = new(values, StringComparer.Ordinal);
    }
    public bool HasRead(string id) { Require(id); return _read.Contains(id); }
    public bool Remember(string id) { Require(id); return _read.Add(id); }
    public string[] Entries => _read.Order(StringComparer.Ordinal).ToArray();
    private static void Require(string id) { if (id is null || !Known.Contains(id)) throw new ArgumentException("Unknown operation hint."); }
}

// Пам’ять інтерфейсу живе окремо від грошового checkpoint і тизера.
public sealed class OperationHintStore
{
    private sealed record State(int Version, string[] Read);
    private readonly string _path;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public OperationHintStore(string path) => _path = Path.GetFullPath(path);
    public OperationHintMemory Read()
    {
        if (!File.Exists(_path)) return new();
        using var input = File.OpenRead(_path);
        var state = JsonSerializer.Deserialize<State>(input, Json);
        if (state is null || state.Version != 1 || state.Read is null) throw new InvalidDataException("Unsupported operation hint state.");
        return new(state.Read);
    }
    public void Write(OperationHintMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, new State(1, memory.Entries), Json); output.Flush(true);
            }
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
