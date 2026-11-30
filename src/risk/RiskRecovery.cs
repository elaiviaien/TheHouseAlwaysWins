namespace House.Risk;

public sealed record RiskRecoveryConfig(
    int CleanRoundsForRelief,
    string CleanRoundEventKey,
    string CleanShiftEventKey)
{
    public void Validate()
    {
        if (CleanRoundsForRelief < 1
            || string.IsNullOrWhiteSpace(CleanRoundEventKey)
            || string.IsNullOrWhiteSpace(CleanShiftEventKey))
            throw new ArgumentException("Invalid risk recovery configuration.");
    }
}

public sealed class RiskRecoveryTracker
{
    private readonly RiskRecoveryConfig _config;
    private int _cleanRoundStreak;

    public RiskRecoveryTracker(RiskRecoveryConfig config, int cleanRoundStreak = 0)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        if (cleanRoundStreak < 0 || cleanRoundStreak >= config.CleanRoundsForRelief)
            throw new ArgumentOutOfRangeException(nameof(cleanRoundStreak));
        _cleanRoundStreak = cleanRoundStreak;
        _config = config;
    }

    public int CleanRoundStreak => _cleanRoundStreak;

    public RiskChange? RecordRound(RiskService risk, int roundNumber, bool trickExposed)
    {
        ArgumentNullException.ThrowIfNull(risk);
        if (roundNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(roundNumber));

        if (trickExposed)
        {
            _cleanRoundStreak = 0;
            return null;
        }

        _cleanRoundStreak++;
        if (_cleanRoundStreak < _config.CleanRoundsForRelief)
            return null;

        _cleanRoundStreak = 0;
        return risk.Apply(_config.CleanRoundEventKey, $"clean-round-{roundNumber}");
    }

    public RiskChange? RecordCleanShift(RiskService risk, int shiftIndex, bool metTarget)
    {
        ArgumentNullException.ThrowIfNull(risk);
        if (!metTarget)
            return null;
        return risk.Apply(_config.CleanShiftEventKey, $"clean-shift-{shiftIndex}");
    }
}
