namespace House.Risk;

public enum RiskAlertLevel
{
    Calm,
    Caution,
    Danger,
    Critical
}

public sealed record RiskAlertSnapshot(
    RiskAlertLevel BossLevel,
    RiskAlertLevel CrowdLevel,
    RiskAlertLevel Overall,
    string StatusText);

public static class RiskAlertEvaluator
{
    public static RiskAlertLevel LevelFor(int value, int maximum, RiskAlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        thresholds.Validate();
        if (maximum <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximum));
        long percent = Math.Clamp(value, 0, maximum) * 100L;
        return percent >= maximum * 100L ? RiskAlertLevel.Critical
            : percent >= (long)maximum * thresholds.DangerPercent ? RiskAlertLevel.Danger
            : percent >= (long)maximum * thresholds.CautionPercent ? RiskAlertLevel.Caution
            : RiskAlertLevel.Calm;
    }

    public static RiskAlertSnapshot Evaluate(RiskService service, RiskAlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(service);
        RiskAlertLevel boss = LevelFor(service.Boss, service.Maximum, thresholds);
        RiskAlertLevel crowd = LevelFor(service.Crowd, service.Maximum, thresholds);
        RiskAlertLevel overall = (RiskAlertLevel)Math.Max((int)boss, (int)crowd);
        string status = overall switch
        {
            RiskAlertLevel.Critical => "Критичний ризик: шкалу заповнено, кожен рух на виду.",
            RiskAlertLevel.Danger => "Небезпечна напруга: за столом уважно стежать.",
            RiskAlertLevel.Caution => "Підвищена увага: дійте обережніше.",
            _ => "Спокійна обстановка за столом."
        };
        return new RiskAlertSnapshot(boss, crowd, overall, status);
    }
}
