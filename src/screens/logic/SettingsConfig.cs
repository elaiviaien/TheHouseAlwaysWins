namespace House.Screens.Logic;

public sealed record SettingsConfig(
    PlayerSettings Defaults,
    string[] AllowedKeys,
    Dictionary<GameAction, string> Labels)
{
    public void Validate()
    {
        if (AllowedKeys is null || AllowedKeys.Length == 0 || AllowedKeys.Distinct().Count() != AllowedKeys.Length
            || Labels is null || Labels.Count != Enum.GetValues<GameAction>().Length
            || Labels.Values.Any(string.IsNullOrWhiteSpace) || Defaults is null
            || Enum.GetValues<GameAction>().Any(action => !Labels.ContainsKey(action)))
            throw new ArgumentException("Invalid settings configuration.");
        Defaults.Validate(this);
    }

    public PlayerSettings FreshDefaults() => Defaults with { Keys = new Dictionary<GameAction, string>(Defaults.Keys) };
}
