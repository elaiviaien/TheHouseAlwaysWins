namespace House.Risk;

public sealed record ShiftRiskPlan(IReadOnlyList<RoundRiskPlan> Rounds, bool MetTarget);
