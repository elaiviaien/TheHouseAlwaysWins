namespace House.Risk;

public sealed record RiskAlertThresholds(int CautionPercent, int DangerPercent)
{
    public void Validate()
    {
        if (CautionPercent <= 0 || DangerPercent <= CautionPercent || DangerPercent >= 100)
            throw new ArgumentException("Risk alert thresholds must be ordered between 0 and 100 percent.");
    }
}
