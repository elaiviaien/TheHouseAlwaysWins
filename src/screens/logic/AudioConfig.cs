namespace House.Screens.Logic;

public sealed record AudioConfig(
    string Music,
    Dictionary<string, string> Effects,
    Dictionary<string, string>? Tracks = null,
    double Duck = 0.3,
    double FadeSeconds = 0.8,
    AudioDynamicsRules? Dynamics = null)
{
    public void Validate()
    {
        Dynamics?.Validate();
        string[] names = { "card", "chips", "warning", "loss" };
        if (Effects is null || names.Any(name => !Effects.ContainsKey(name))
            || !ValidPath(Music) || Effects.Values.Any(path => !ValidPath(path))
            || (Tracks is not null && Tracks.Values.Any(path => !ValidPath(path)))
            || !double.IsFinite(Duck) || Duck <= 0 || Duck > 1
            || !double.IsFinite(FadeSeconds) || FadeSeconds <= 0)
            throw new ArgumentException("Audio requires music, four base effects, safe asset paths and finite mixing values.");
    }

    private static bool ValidPath(string path) => !string.IsNullOrWhiteSpace(path)
        && path.StartsWith("res://assets/audio/", StringComparison.Ordinal)
        && path.EndsWith(".wav", StringComparison.Ordinal)
        && !path.Contains("..", StringComparison.Ordinal);
}
