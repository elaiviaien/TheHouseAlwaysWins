namespace House.Risk;

public static class RoundRisk
{
    public static RiskChange? ApplyRoundResult(
        RiskService risk, RoundRiskConfig config, int roundNumber, decimal casinoProfit)
    {
        ArgumentNullException.ThrowIfNull(risk);
        ArgumentNullException.ThrowIfNull(config);
        if (roundNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(roundNumber));
        if (casinoProfit == 0)
            return null;
        return risk.Apply(casinoProfit < 0 ? config.LossEventKey : config.GainEventKey, $"round-{roundNumber}");
    }

    public static RiskChange? ApplyShiftEnd(RiskService risk, RoundRiskConfig config, bool metTarget)
    {
        ArgumentNullException.ThrowIfNull(risk);
        ArgumentNullException.ThrowIfNull(config);
        return metTarget ? null : risk.Apply(config.MissedTargetEventKey, "shift-end");
    }
}
