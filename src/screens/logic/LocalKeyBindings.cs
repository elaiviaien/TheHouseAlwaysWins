namespace House.Screens.Logic;

public sealed class LocalKeyBindings
{
    private readonly Dictionary<string, string> _physical = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, string> Keys => _physical;

    public LocalKeyBindings(
        SettingsConfig config,
        PlayerSettings settings,
        IReadOnlyList<string> logicalKeys,
        IEnumerable<string> reserved)
    {
        if (logicalKeys.Count != logicalKeys.Distinct(StringComparer.Ordinal).Count())
            throw new ArgumentException("Local actions must be unique.", nameof(logicalKeys));

        var configured = config.Defaults.Keys.ToDictionary(
            pair => pair.Value,
            pair => settings.Keys[pair.Key],
            StringComparer.Ordinal);
        var used = settings.Keys.Values.Concat(reserved).Append("F11").Append("Escape")
            .ToHashSet(StringComparer.Ordinal);

        foreach (string logical in logicalKeys)
        {
            if (configured.TryGetValue(logical, out string? physical))
                _physical.Add(logical, physical);
        }

        foreach (string logical in logicalKeys)
        {
            if (_physical.ContainsKey(logical))
                continue;
            string selected = config.AllowedKeys.Contains(logical, StringComparer.Ordinal) && !used.Contains(logical)
                ? logical
                : config.AllowedKeys.FirstOrDefault(candidate => !used.Contains(candidate))
                    ?? throw new InvalidOperationException("No free key remains for a local action.");
            _physical.Add(logical, selected);
            used.Add(selected);
        }
    }

    public string Physical(string logical) => _physical[logical];
    public string? Logical(string physical) => _physical.FirstOrDefault(pair => pair.Value == physical).Key;
}
