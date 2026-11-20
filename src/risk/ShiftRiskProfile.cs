namespace House.Risk;

public sealed record ShiftRiskProfile(string Name, Dictionary<string, RiskDelta> Overrides);
