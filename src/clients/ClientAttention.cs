namespace House.Clients;

public enum ClientAttentionSignal
{
    Relaxed,
    WatchingHands,
    Suspicious,
    CallsTableAttention
}

public sealed record AttentionConfig(
    int Maximum,
    int WatchingThreshold,
    int AlertThreshold,
    int QuietDelta,
    int VisibleDelta)
{
    public void Validate()
    {
        if (Maximum <= 0 || WatchingThreshold <= 0 || AlertThreshold <= WatchingThreshold
            || AlertThreshold >= Maximum || QuietDelta <= 0 || VisibleDelta < QuietDelta)
            throw new ArgumentException("Invalid attention thresholds.");
    }
}

public sealed record AttentionChange(ClientAttentionSignal Signal, bool Overflow, bool Replayed);

public sealed class ClientAttention
{
    private readonly AttentionConfig _config;
    private readonly Dictionary<string, bool> _attempts = new();
    private int _suspicion;

    public ClientAttention(AttentionConfig config, int initial = 0)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        if (initial < 0 || initial > config.Maximum)
            throw new ArgumentOutOfRangeException(nameof(initial));
        _config = config;
        _suspicion = initial;
    }

    public int Attempts => _attempts.Count;
    public int Suspicion => _suspicion;

    public ClientAttentionSignal Signal => _suspicion >= _config.Maximum
        ? ClientAttentionSignal.CallsTableAttention
        : _suspicion >= _config.AlertThreshold
            ? ClientAttentionSignal.Suspicious
            : _suspicion >= _config.WatchingThreshold
                ? ClientAttentionSignal.WatchingHands
                : ClientAttentionSignal.Relaxed;

    public AttentionChange RegisterTrick(string eventId, bool visible)
    {
        if (string.IsNullOrWhiteSpace(eventId))
            throw new ArgumentException("Trick observation needs a scoped identity.", nameof(eventId));
        if (_attempts.TryGetValue(eventId, out bool previous))
        {
            if (previous != visible)
                throw new InvalidOperationException("Trick identity has conflicting visibility.");
            return new AttentionChange(Signal, false, true);
        }

        int before = _suspicion;
        _suspicion = (int)Math.Min(_config.Maximum, (long)_suspicion + (visible ? _config.VisibleDelta : _config.QuietDelta));
        _attempts.Add(eventId, visible);
        return new AttentionChange(Signal, before < _config.Maximum && _suspicion == _config.Maximum, false);
    }

    public int CoolDown(int delta)
    {
        if (delta < 0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        int before = _suspicion;
        _suspicion = Math.Max(0, _suspicion - delta);
        return before - _suspicion;
    }
}
