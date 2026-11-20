namespace House.Risk;

public sealed record RiskAuditResult(
    int ShiftIndex,
    int StartBoss,
    int StartCrowd,
    int PeakBoss,
    int PeakCrowd,
    int FinalBoss,
    int FinalCrowd,
    RiskAlertLevel FinalAlert,
    bool StayedBelowCritical);

public static class ShiftRiskAudit
{
    public static IReadOnlyList<RiskAuditResult> Run(
        RiskSettings settings,
        ShiftRiskBalance balance,
        RiskAlertThresholds thresholds,
        IReadOnlyList<ShiftRiskPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(plans);

        var results = new List<RiskAuditResult>(plans.Count);
        int boss = 0;
        int crowd = 0;
        for (int shift = 0; shift < plans.Count; shift++)
        {
            RiskService service = balance.StartShift(settings, shift, boss, crowd);
            RiskAuditResult result = RunShift(service, balance, thresholds, shift, plans[shift]);
            results.Add(result);
            boss = result.FinalBoss;
            crowd = result.FinalCrowd;
        }
        return results.AsReadOnly();
    }

    private static RiskAuditResult RunShift(
        RiskService service,
        ShiftRiskBalance balance,
        RiskAlertThresholds thresholds,
        int shiftIndex,
        ShiftRiskPlan plan)
    {
        var tracker = new RiskRecoveryTracker(balance.Recovery);
        int startBoss = service.Boss;
        int startCrowd = service.Crowd;
        int peakBoss = startBoss;
        int peakCrowd = startCrowd;

        for (int index = 0; index < plan.Rounds.Count; index++)
        {
            int round = index + 1;
            RoundRiskPlan step = plan.Rounds[index];
            bool exposed = !string.IsNullOrWhiteSpace(step.ExposureEvent);
            if (exposed)
                TrickRiskBridge.ApplyTrickExposure(service, step.ExposureEvent!, $"trick-{round}");
            RoundRisk.ApplyRoundResult(service, balance.Outcome, round, step.CasinoProfit);
            TrackPeaks();
            tracker.RecordRound(service, round, exposed);
        }

        RoundRisk.ApplyShiftEnd(service, balance.Outcome, plan.MetTarget);
        tracker.RecordCleanShift(service, shiftIndex, plan.MetTarget);
        TrackPeaks();

        return new RiskAuditResult(
            shiftIndex,
            startBoss,
            startCrowd,
            peakBoss,
            peakCrowd,
            service.Boss,
            service.Crowd,
            RiskAlertEvaluator.Evaluate(service, thresholds).Overall,
            peakBoss < service.Maximum && peakCrowd < service.Maximum);

        void TrackPeaks()
        {
            peakBoss = Math.Max(peakBoss, service.Boss);
            peakCrowd = Math.Max(peakCrowd, service.Crowd);
        }
    }
}
