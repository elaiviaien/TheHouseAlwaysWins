namespace House.Risk;

public sealed record RoundRiskConfig(string LossEventKey, string GainEventKey, string MissedTargetEventKey)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(LossEventKey)
            || string.IsNullOrWhiteSpace(GainEventKey)
            || string.IsNullOrWhiteSpace(MissedTargetEventKey))
            throw new ArgumentException("Invalid round risk configuration.");
    }
}
