namespace House.Risk;

public sealed record RiskEvent(int Boss, int Crowd, string Cause);

public sealed record RiskSettings(int Maximum, Dictionary<string, RiskEvent> Events);

public sealed record RiskChange(int BossDelta, int CrowdDelta, string Cause);

public sealed class RiskService
{
    private readonly Dictionary<string, RiskEvent> _events;
    private readonly Dictionary<string, string> _applied = new();

    public RiskService(RiskSettings settings, int boss = 0, int crowd = 0)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Maximum <= 0 || settings.Events is null || settings.Events.Count == 0
            || settings.Events.Values.Any(entry => entry is null || string.IsNullOrWhiteSpace(entry.Cause)))
            throw new ArgumentException("Invalid risk settings.", nameof(settings));
        if (boss < 0 || boss > settings.Maximum)
            throw new ArgumentOutOfRangeException(nameof(boss));
        if (crowd < 0 || crowd > settings.Maximum)
            throw new ArgumentOutOfRangeException(nameof(crowd));

        Maximum = settings.Maximum;
        _events = new Dictionary<string, RiskEvent>(settings.Events);
        Boss = boss;
        Crowd = crowd;
    }

    public int Maximum { get; }
    public int Boss { get; private set; }
    public int Crowd { get; private set; }

    public void RequireEvents(params string[] eventTypes)
    {
        foreach (string type in eventTypes)
            if (!_events.ContainsKey(type))
                throw new ArgumentException($"Missing risk event: {type}", nameof(eventTypes));
    }

    public RiskChange? Apply(string eventType, string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId))
            throw new ArgumentException("A risk event needs an ID.", nameof(eventId));
        if (!_events.TryGetValue(eventType, out RiskEvent? entry))
            throw new ArgumentException("Unknown risk event.", nameof(eventType));
        if (_applied.TryGetValue(eventId, out string? previous))
        {
            if (previous != eventType)
                throw new InvalidOperationException("The ID belongs to a different event.");
            return null;
        }

        int boss = (int)Math.Clamp((long)Boss + entry.Boss, 0, Maximum);
        int crowd = (int)Math.Clamp((long)Crowd + entry.Crowd, 0, Maximum);
        var change = new RiskChange(boss - Boss, crowd - Crowd, entry.Cause);
        Boss = boss;
        Crowd = crowd;
        _applied.Add(eventId, eventType);
        return change;
    }
}
