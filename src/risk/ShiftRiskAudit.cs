namespace House.Risk;

public sealed record RiskAuditResult(
    int PeakBoss,
    int PeakCrowd,
    int FinalBoss,
    int FinalCrowd,
    RiskAlertLevel FinalAlert,
    bool StayedBelowCritical);

public static class ShiftRiskAudit
{
    public static RiskAuditResult RunStandardShiftAudit(
        RiskSettings settings,
        RiskRecoveryConfig recoveryConfig,
        IReadOnlyList<(int Round, string? ExposureEvent)> rounds,
        bool metTarget)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(recoveryConfig);
        ArgumentNullException.ThrowIfNull(rounds);

        var service = new RiskService(settings);
        var tracker = new RiskRecoveryTracker(recoveryConfig);
        int peakBoss = 0;
        int peakCrowd = 0;

        foreach ((int round, string? exposureEvent) in rounds)
        {
            bool exposed = !string.IsNullOrWhiteSpace(exposureEvent);
            if (exposed)
                service.Apply(exposureEvent!, $"audit-r{round}-{exposureEvent}");

            tracker.RecordRound(service, round, exposed);
            peakBoss = Math.Max(peakBoss, service.Boss);
            peakCrowd = Math.Max(peakCrowd, service.Crowd);
        }

        if (!metTarget)
            service.Apply("missed-target", "audit-shift-miss");
        else
            tracker.RecordCleanShift(service, 0, metTarget: true);

        peakBoss = Math.Max(peakBoss, service.Boss);
        peakCrowd = Math.Max(peakCrowd, service.Crowd);
        RiskAlertSnapshot alert = RiskAlertEvaluator.Evaluate(service);
        return new RiskAuditResult(
            peakBoss,
            peakCrowd,
            service.Boss,
            service.Crowd,
            alert.Overall,
            peakBoss < service.Maximum && peakCrowd < service.Maximum);
    }
}
