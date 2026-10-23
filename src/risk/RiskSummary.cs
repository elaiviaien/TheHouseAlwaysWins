namespace House.Risk;

public sealed record RiskSummarySnapshot(int Boss, int Crowd, int Maximum, string Headline);

public static class RiskSummary
{
    public static RiskSummarySnapshot FromService(RiskService risk)
    {
        ArgumentNullException.ThrowIfNull(risk);
        string headline = $"Гнів боса {risk.Boss}/{risk.Maximum} · Підозра залу {risk.Crowd}/{risk.Maximum}";
        return new RiskSummarySnapshot(risk.Boss, risk.Crowd, risk.Maximum, headline);
    }

    public static string FormatChange(RiskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var parts = new List<string>();
        if (change.BossDelta != 0)
            parts.Add($"Гнів {(change.BossDelta > 0 ? "+" : "")}{change.BossDelta}");
        if (change.CrowdDelta != 0)
            parts.Add($"Підозра {(change.CrowdDelta > 0 ? "+" : "")}{change.CrowdDelta}");
        string prefix = parts.Count == 0 ? "Без змін" : string.Join(", ", parts);
        return $"{prefix}: {change.Cause}";
    }
}
