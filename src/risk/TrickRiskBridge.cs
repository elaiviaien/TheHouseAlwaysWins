namespace House.Risk;

public static class TrickRiskBridge
{
    public static RiskChange? ApplyTrickExposure(RiskService risk, string tableEventType, string eventId)
    {
        ArgumentNullException.ThrowIfNull(risk);
        return risk.Apply(tableEventType, eventId);
    }
}
