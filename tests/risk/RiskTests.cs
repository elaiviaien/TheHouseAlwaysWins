using System.Text.Json;
using House.Core;
using House.Risk;

public class RiskTests
{
    [Fact]
    public void RiskClampsAndRetriedEventsAreIgnored()
    {
        var risk = new RiskService(new RiskSettings(10, new()
        {
            ["loss"] = new RiskEvent(7, 0, "Збиток."),
            ["trick"] = new RiskEvent(0, 9, "Трюк помітили.")
        }));

        Assert.Equal(new RiskChange(7, 0, "Збиток."), risk.Apply("loss", "r1"));
        Assert.Null(risk.Apply("loss", "r1"));
        Assert.Throws<InvalidOperationException>(() => risk.Apply("trick", "r1"));
        Assert.Equal(new RiskChange(3, 0, "Збиток."), risk.Apply("loss", "r2"));
        Assert.Equal(new RiskChange(0, 9, "Трюк помітили."), risk.Apply("trick", "r3"));
        Assert.Equal(10, risk.Boss);
        Assert.Equal(9, risk.Crowd);
    }

    [Fact]
    public void TrickExposureRaisesCrowdRisk()
    {
        RiskService tableRisk = RiskAfterTricks(out var firstTrick);
        Assert.Equal(12, firstTrick!.CrowdDelta);
        Assert.Equal(37, tableRisk.Crowd);
    }

    [Fact]
    public void SummaryShowsCrowdRiskAndItsCause()
    {
        RiskService tableRisk = RiskAfterTricks(out var swap);
        var summary = RiskSummary.FromService(tableRisk);
        string formatted = RiskSummary.FormatChange(swap!);
        Assert.Equal(37, summary.Crowd);
        Assert.Contains("37/100", summary.Headline);
        Assert.Equal("Підозра +12: Підміну карти помітили за столом.", formatted);
    }

    [Fact]
    public void AlertIncreasesAsCrowdRiskRises()
    {
        RiskService tableRisk = RiskAfterTricks(out _);
        var thresholds = Load<RiskAlertThresholds>("alerts.json");
        var alertCalm = RiskAlertEvaluator.Evaluate(tableRisk, thresholds);
        if (alertCalm.Overall != RiskAlertLevel.Calm)
            throw new InvalidOperationException("Crowd 37/100 should still be Calm before 40% threshold.");
        tableRisk.Apply("magnet-overheat", "t4");
        var alertCaution = RiskAlertEvaluator.Evaluate(tableRisk, thresholds);
        if (alertCaution.Overall != RiskAlertLevel.Caution)
            throw new InvalidOperationException("Crowd 51/100 must trigger Caution alert.");
        tableRisk.Apply("magnet-overheat", "t5");
        tableRisk.Apply("magnet-overheat", "t6");
        var alertDanger = RiskAlertEvaluator.Evaluate(tableRisk, thresholds);
        if (alertDanger.Overall != RiskAlertLevel.Danger || string.IsNullOrWhiteSpace(alertDanger.StatusText))
            throw new InvalidOperationException("Crowd 79/100 must trigger Danger alert with Ukrainian status.");
    }

    [Fact]
    public void CleanRoundsAndCleanShiftReduceRisk()
    {
        var recoveryRisk = new RiskService(new RiskSettings(100, new()
        {
            ["failed-swap"] = new RiskEvent(0, 12, "Підміну карти помітили за столом."),
            ["clean-round-calm"] = new RiskEvent(0, -4, "Серія чистих раундів заспокоїла гостей."),
            ["clean-shift-relief"] = new RiskEvent(-8, -6, "Спокійна зміна знизила напругу боса й залу.")
        }));
        recoveryRisk.Apply("failed-swap", "swap-1");
        var tracker = new RiskRecoveryTracker(new RiskRecoveryConfig(2, "clean-round-calm", "clean-shift-relief"));
        if (tracker.RecordRound(recoveryRisk, 1, trickExposed: false) is not null)
            throw new InvalidOperationException("First clean round should not trigger relief yet.");
        tracker = new RiskRecoveryTracker(new RiskRecoveryConfig(2, "clean-round-calm", "clean-shift-relief"), tracker.CleanRoundStreak);
        var calmChange = tracker.RecordRound(recoveryRisk, 2, trickExposed: false);
        if (calmChange?.CrowdDelta != -4 || recoveryRisk.Crowd != 8)
            throw new InvalidOperationException("Second clean round must reduce crowd suspicion by 4.");
        var shiftRelief = tracker.RecordCleanShift(recoveryRisk, shiftIndex: 0, metTarget: true);
        if (shiftRelief?.CrowdDelta != -6 || recoveryRisk.Crowd != 2)
            throw new InvalidOperationException("Clean shift relief must reduce crowd suspicion by 6.");
    }

    [Fact]
    public void EachShiftDefinesAllEventsWithUkrainianCauses()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        Assert.Equal(ShiftCount, balance.Shifts.Length);
        for (int shift = 0; shift < ShiftCount; shift++)
            Assert.True(settings.Events.Keys.ToHashSet().SetEquals(balance.SettingsFor(settings, shift).Events.Keys));
        foreach (RiskEvent entry in settings.Events.Values)
            Assert.True(entry.Cause.Any(letter => letter is >= 'А' and <= 'я' or 'і' or 'ї' or 'є' or 'ґ') && entry.Cause.EndsWith('.'));
        Assert.Throws<ArgumentOutOfRangeException>(() => balance.SettingsFor(settings, ShiftCount));
        Assert.ThrowsAny<ArgumentException>(() => (balance with
        {
            Shifts = new[] { new ShiftRiskProfile("Тест", new() { ["missing"] = new RiskDelta(1, 1) }) }
        }).SettingsFor(settings, 0));
    }

    [Fact]
    public void ShippedRulesReduceRiskAfterCleanPlay()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        var shippedRisk = new RiskService(settings);
        shippedRisk.Apply("failed-swap", "shipped-swap");
        var shippedTracker = new RiskRecoveryTracker(balance.Recovery);
        shippedTracker.RecordRound(shippedRisk, 1, trickExposed: false);
        Assert.Equal(-4, shippedTracker.RecordRound(shippedRisk, 2, trickExposed: false)!.CrowdDelta);
        Assert.Equal(-6, shippedTracker.RecordCleanShift(shippedRisk, 0, metTarget: true)!.CrowdDelta);
        Assert.Equal(2, shippedRisk.Crowd);
    }

    [Fact]
    public void PenaltiesIncreaseAcrossShifts()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        string[] penalties = { "round-loss", "missed-target", "noticed-trick", "failed-swap", "magnet-overheat", "dice-exposed", "micro-challenge-fail" };
        for (int shift = 1; shift < ShiftCount; shift++)
        {
            Dictionary<string, RiskEvent> before = balance.SettingsFor(settings, shift - 1).Events;
            Dictionary<string, RiskEvent> after = balance.SettingsFor(settings, shift).Events;
            foreach (string key in penalties)
                Assert.True(after[key].Boss >= before[key].Boss && after[key].Crowd >= before[key].Crowd
                    && after[key].Cause == before[key].Cause);
            Assert.True(penalties.Sum(key => after[key].Boss + after[key].Crowd) > penalties.Sum(key => before[key].Boss + before[key].Crowd));
        }
    }

    [Fact]
    public void RestartRestoresRiskAndLaterShiftsCarryOverCrowdRisk()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        RiskService restored = balance.StartShift(settings, 0, boss: 20, crowd: 30);
        Assert.Equal(20, restored.Boss);
        Assert.Equal(30, restored.Crowd);
        RiskService nextShift = balance.StartShift(settings, 1, boss: 20, crowd: 30);
        Assert.Equal(20, nextShift.Boss);
        Assert.Equal(15, nextShift.Crowd);
        Assert.Equal(0, balance.StartShift(settings, 2, boss: 0, crowd: 5).Crowd);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RiskService(settings, boss: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RiskService(settings, crowd: settings.Maximum + 1));
        Assert.ThrowsAny<ArgumentException>(() => nextShift.RequireEvents("missing"));

        RiskService outcome = balance.StartShift(settings, 0, boss: 10);
        Assert.Equal(new RiskChange(5, 0, "Казино втратило гроші в раунді."), RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 1, -10m)!);
        Assert.True(RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 1, -10m) is null);
        Assert.Equal(-4, RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 2, 10m)!.BossDelta);
        Assert.True(RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 3, 0m) is null);
        Assert.True(RoundRisk.ApplyShiftEnd(outcome, balance.Outcome, metTarget: true) is null);
        Assert.Equal(15, RoundRisk.ApplyShiftEnd(outcome, balance.Outcome, metTarget: false)!.BossDelta);
    }

    [Fact]
    public void CampaignAuditCarriesRiskAcrossShifts()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        var thresholds = Load<RiskAlertThresholds>("alerts.json");
        var plannedShift = new ShiftRiskPlan(new RoundRiskPlan[]
        {
            new(10m, "failed-swap"), new(5m), new(-5m), new(10m, "magnet-overheat"), new(5m), new(5m)
        }, MetTarget: true);
        var audit = ShiftRiskAudit.Run(settings, balance, thresholds, new[] { plannedShift, plannedShift, plannedShift });
        Assert.Equal(ShiftCount, audit.Count);
        Assert.True(audit.All(result => result.StayedBelowCritical && result.FinalCrowd < result.PeakCrowd));
        Assert.Equal(12, audit[0].FinalCrowd);
        Assert.Equal(0, audit[1].StartCrowd);
        Assert.True(audit[2].PeakCrowd > audit[0].PeakCrowd);
    }

    [Fact]
    public void CarelessPlayAndRepeatedLossesIncreasePeakRisk()
    {
        var settings = Load<RiskSettings>("first-shift.json");
        var balance = Load<ShiftRiskBalance>("shift-balance.json");
        var thresholds = Load<RiskAlertThresholds>("alerts.json");
        const int Seeds = 2000;
        var careful = RunCampaigns(exposurePercent: 10, lossPercent: 35, missPercent: 10);
        var careless = RunCampaigns(exposurePercent: 90, lossPercent: 35, missPercent: 10);
        var losing = RunCampaigns(exposurePercent: 0, lossPercent: 90, missPercent: 100);
        Assert.Equal(careful, RunCampaigns(exposurePercent: 10, lossPercent: 35, missPercent: 10));
        Assert.True(careful.Critical <= Seeds / 100);
        Assert.True(careless.Crowd > careful.Crowd + 25 && careless.Critical > Seeds / 10);
        Assert.True(losing.Boss > careful.Boss + 25);

        (double Boss, double Crowd, int Critical) RunCampaigns(int exposurePercent, int lossPercent, int missPercent)
        {
            string[] exposures = { "noticed-trick", "failed-swap", "magnet-overheat", "dice-exposed", "micro-challenge-fail" };
            long boss = 0, crowd = 0;
            int critical = 0;
            for (int seed = 0; seed < Seeds; seed++)
            {
                IRandom random = new SeededRandom(seed);
                ShiftRiskPlan[] plans = Enumerable.Range(0, ShiftCount).Select(_ => new ShiftRiskPlan(
                    Enumerable.Range(0, 6).Select(_ => new RoundRiskPlan(
                        random.NextInt(100) < lossPercent ? -10m : 10m,
                        random.NextInt(100) < exposurePercent ? exposures[random.NextInt(exposures.Length)] : null)).ToArray(),
                    random.NextInt(100) >= missPercent)).ToArray();
                IReadOnlyList<RiskAuditResult> run = ShiftRiskAudit.Run(settings, balance, thresholds, plans);
                boss += run.Max(result => result.PeakBoss);
                crowd += run.Max(result => result.PeakCrowd);
                if (run.Any(result => !result.StayedBelowCritical))
                    critical++;
            }
            return ((double)boss / Seeds, (double)crowd / Seeds, critical);
        }
    }

    private const int ShiftCount = 3;

    private static RiskService RiskAfterTricks(out RiskChange? firstTrick)
    {
        var risk = new RiskService(new RiskSettings(100, new()
        {
            ["failed-swap"] = new RiskEvent(0, 12, "Підміну карти помітили за столом."),
            ["magnet-overheat"] = new RiskEvent(0, 14, "Перегрів магніту привернув увагу за колесом рулетки."),
            ["dice-exposed"] = new RiskEvent(0, 11, "Неприродний кидок костей викликав підозру.")
        }));
        firstTrick = TrickRiskBridge.ApplyTrickExposure(risk, "failed-swap", "t1");
        Assert.Equal(14, TrickRiskBridge.ApplyTrickExposure(risk, "magnet-overheat", "t2")?.CrowdDelta);
        Assert.Equal(11, TrickRiskBridge.ApplyTrickExposure(risk, "dice-exposed", "t3")?.CrowdDelta);
        return risk;
    }

    private static T Load<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", file)))
        ?? throw new InvalidOperationException($"Empty configuration: {file}");
}
