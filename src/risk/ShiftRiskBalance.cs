namespace House.Risk;

public sealed record ShiftRiskBalance(
    string NewShiftEventKey,
    RoundRiskConfig Outcome,
    RiskRecoveryConfig Recovery,
    ShiftRiskProfile[] Shifts)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(NewShiftEventKey) || Outcome is null || Recovery is null
            || Shifts is null || Shifts.Length == 0
            || Shifts.Any(shift => shift is null || string.IsNullOrWhiteSpace(shift.Name) || shift.Overrides is null
                || shift.Overrides.Values.Any(delta => delta is null)))
            throw new ArgumentException("Invalid shift risk balance.");
        Outcome.Validate();
        Recovery.Validate();
    }

    public RiskSettings SettingsFor(RiskSettings baseSettings, int shiftIndex)
    {
        ArgumentNullException.ThrowIfNull(baseSettings);
        Validate();
        if (shiftIndex < 0 || shiftIndex >= Shifts.Length)
            throw new ArgumentOutOfRangeException(nameof(shiftIndex));
        if (baseSettings.Events is null)
            throw new ArgumentException("Base risk events are required.", nameof(baseSettings));

        var events = new Dictionary<string, RiskEvent>(baseSettings.Events);
        foreach ((string key, RiskDelta delta) in Shifts[shiftIndex].Overrides)
        {
            if (!events.TryGetValue(key, out RiskEvent? entry))
                throw new ArgumentException($"Unknown risk event override: {key}");
            events[key] = entry with { Boss = delta.Boss, Crowd = delta.Crowd };
        }
        return new RiskSettings(baseSettings.Maximum, events);
    }

    /// <summary>Шкали передаються такими, якими вони були наприкінці попередньої зміни.</summary>
    public RiskService StartShift(RiskSettings baseSettings, int shiftIndex, int boss = 0, int crowd = 0, bool applyStartRelief = true)
    {
        var service = new RiskService(SettingsFor(baseSettings, shiftIndex), boss, crowd);
        service.RequireEvents(
            NewShiftEventKey,
            Outcome.LossEventKey,
            Outcome.GainEventKey,
            Outcome.MissedTargetEventKey,
            Recovery.CleanRoundEventKey,
            Recovery.CleanShiftEventKey);
        if (applyStartRelief && shiftIndex > 0)
            service.Apply(NewShiftEventKey, $"shift-{shiftIndex}-start");
        return service;
    }
}
