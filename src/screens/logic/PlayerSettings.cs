using System.Text.Json.Serialization;

namespace House.Screens.Logic;

public sealed record PlayerSettings(
    [property: JsonRequired] int Version,
    [property: JsonRequired] double MusicVolume,
    [property: JsonRequired] double EffectsVolume,
    [property: JsonRequired] bool Muted,
    [property: JsonRequired] bool ExtendedTiming,
    [property: JsonRequired] Dictionary<GameAction, string> Keys,
    bool Fullscreen = false)
{
    public void Validate(SettingsConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (Version != 1
            || !double.IsFinite(MusicVolume) || MusicVolume < 0 || MusicVolume > 1
            || !double.IsFinite(EffectsVolume) || EffectsVolume < 0 || EffectsVolume > 1
            || Keys is null || Keys.Count != Enum.GetValues<GameAction>().Length
            || Keys.Values.Distinct().Count() != Keys.Count)
            throw new ArgumentException("Invalid settings or duplicate keys.");

        foreach (GameAction action in Enum.GetValues<GameAction>())
        {
            if (!Keys.TryGetValue(action, out string? key) || !config.AllowedKeys.Contains(key))
                throw new ArgumentException("Missing action or unsupported key.");
        }

        if (Keys.Any(item => item.Value == "Escape" && item.Key != GameAction.Pause))
            throw new ArgumentException("Escape is reserved for pause and cancellation.");
    }

    public PlayerSettings Bind(SettingsConfig config, GameAction action, string key)
    {
        if (!Enum.IsDefined(action))
            throw new ArgumentOutOfRangeException(nameof(action));
        var keys = new Dictionary<GameAction, string>(Keys) { [action] = key };
        var next = this with { Keys = keys };
        next.Validate(config);
        return next;
    }
}
