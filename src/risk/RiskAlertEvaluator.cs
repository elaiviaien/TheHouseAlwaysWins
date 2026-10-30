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
    public static RiskAlertLevel LevelFor(int value, int maximum)
    {
        if (maximum <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximum));
        int clamped = Math.Clamp(value, 0, maximum);
        double ratio = (double)clamped / maximum;
        return ratio >= 1.0 ? RiskAlertLevel.Critical
            : ratio >= 0.7 ? RiskAlertLevel.Danger
            : ratio >= 0.4 ? RiskAlertLevel.Caution
            : RiskAlertLevel.Calm;
    }

    public static RiskAlertSnapshot Evaluate(RiskService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        RiskAlertLevel boss = LevelFor(service.Boss, service.Maximum);
        RiskAlertLevel crowd = LevelFor(service.Crowd, service.Maximum);
        RiskAlertLevel overall = (RiskAlertLevel)Math.Max((int)boss, (int)crowd);
        string status = overall switch
        {
            RiskAlertLevel.Critical => "Критичний ризик: зміну може бути перервано.",
            RiskAlertLevel.Danger => "Небезпечна напруга: за столом уважно стежать.",
            RiskAlertLevel.Caution => "Підвищена увага: дійте обережніше.",
            _ => "Спокійна обстановка за столом."
        };
        return new RiskAlertSnapshot(boss, crowd, overall, status);
    }
}
