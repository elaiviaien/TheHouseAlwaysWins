using System.Text.Json;
using House.Core;
using House.Core.Checks;
using House.Risk;

var thresholds = Load<RiskAlertThresholds>("alerts.json");

var risk = new RiskService(new RiskSettings(10, new()
{
    ["loss"] = new RiskEvent(7, 0, "Збиток."),
    ["trick"] = new RiskEvent(0, 9, "Трюк помітили.")
}));

if (risk.Apply("loss", "r1") != new RiskChange(7, 0, "Збиток.")
    || risk.Apply("loss", "r1") is not null
    || risk.Apply("loss", "r2") != new RiskChange(3, 0, "Збиток.")
    || risk.Apply("trick", "r3") != new RiskChange(0, 9, "Трюк помітили.")
    || risk.Boss != 10 || risk.Crowd != 9)
    throw new InvalidOperationException("Risk must clamp, keep both scales separate, and apply each event once.");
Console.WriteLine("PASS: separate risk scales, actual deltas and duplicate prevention");

var tableRisk = new RiskService(new RiskSettings(100, new()
{
    ["failed-swap"] = new RiskEvent(0, 12, "Підміну карти помітили за столом."),
    ["magnet-overheat"] = new RiskEvent(0, 14, "Перегрів магніту привернув увагу за колесом рулетки."),
    ["dice-exposed"] = new RiskEvent(0, 11, "Неприродний кидок костей викликав підозру.")
}));

var swap = TrickRiskBridge.ApplyTrickExposure(tableRisk, "failed-swap", "t1");
var magnet = TrickRiskBridge.ApplyTrickExposure(tableRisk, "magnet-overheat", "t2");
var dice = TrickRiskBridge.ApplyTrickExposure(tableRisk, "dice-exposed", "t3");

if (swap?.CrowdDelta != 12 || magnet?.CrowdDelta != 14 || dice?.CrowdDelta != 11 || tableRisk.Crowd != 37)
    throw new InvalidOperationException("Table trick exposures must apply exact crowd risk deltas.");
Console.WriteLine("PASS: table trick exposure risk events");

var summary = RiskSummary.FromService(tableRisk);
string formatted = RiskSummary.FormatChange(swap!);
if (summary.Crowd != 37 || !summary.Headline.Contains("37/100")
    || formatted != "Підозра +12: Підміну карти помітили за столом.")
    throw new InvalidOperationException($"Unexpected risk summary or formatting: {formatted}");
Console.WriteLine("PASS: shift risk summary and change formatting");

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
Console.WriteLine("PASS: risk alert threshold evaluation");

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
Console.WriteLine("PASS: clean-round risk recovery and shift relief");

var settings = Load<RiskSettings>("first-shift.json");
var balance = Load<ShiftRiskBalance>("shift-balance.json");
const int ShiftCount = 3;
Check.Equal(ShiftCount, balance.Shifts.Length);
for (int shift = 0; shift < ShiftCount; shift++)
    Check.True(settings.Events.Keys.ToHashSet().SetEquals(balance.SettingsFor(settings, shift).Events.Keys));
foreach (RiskEvent entry in settings.Events.Values)
    Check.True(entry.Cause.Any(letter => letter is >= 'А' and <= 'я' or 'і' or 'ї' or 'є' or 'ґ') && entry.Cause.EndsWith('.'));
Check.Throws<ArgumentOutOfRangeException>(() => balance.SettingsFor(settings, ShiftCount));
Check.Throws<ArgumentException>(() => (balance with
{
    Shifts = new[] { new ShiftRiskProfile("Тест", new() { ["missing"] = new RiskDelta(1, 1) }) }
}).SettingsFor(settings, 0));
Console.WriteLine("PASS: shipped risk configs load, stay complete and carry Ukrainian causes");

var shippedRisk = new RiskService(settings);
shippedRisk.Apply("failed-swap", "shipped-swap");
var shippedTracker = new RiskRecoveryTracker(balance.Recovery);
shippedTracker.RecordRound(shippedRisk, 1, trickExposed: false);
Check.Equal(-4, shippedTracker.RecordRound(shippedRisk, 2, trickExposed: false)!.CrowdDelta);
Check.Equal(-6, shippedTracker.RecordCleanShift(shippedRisk, 0, metTarget: true)!.CrowdDelta);
Check.Equal(2, shippedRisk.Crowd);
Console.WriteLine("PASS: shipped risk configs drive clean-round recovery");

string[] penalties = { "round-loss", "missed-target", "noticed-trick", "failed-swap", "magnet-overheat", "dice-exposed", "micro-challenge-fail" };
for (int shift = 1; shift < ShiftCount; shift++)
{
    Dictionary<string, RiskEvent> before = balance.SettingsFor(settings, shift - 1).Events;
    Dictionary<string, RiskEvent> after = balance.SettingsFor(settings, shift).Events;
    foreach (string key in penalties)
        Check.True(after[key].Boss >= before[key].Boss && after[key].Crowd >= before[key].Crowd
            && after[key].Cause == before[key].Cause);
    Check.True(penalties.Sum(key => after[key].Boss + after[key].Crowd) > penalties.Sum(key => before[key].Boss + before[key].Crowd));
}
Console.WriteLine("PASS: risk penalties grow across three shifts");

RiskService restored = balance.StartShift(settings, 0, boss: 20, crowd: 30);
Check.Equal(20, restored.Boss);
Check.Equal(30, restored.Crowd);
RiskService nextShift = balance.StartShift(settings, 1, boss: 20, crowd: 30);
Check.Equal(20, nextShift.Boss);
Check.Equal(15, nextShift.Crowd);
Check.Equal(0, balance.StartShift(settings, 2, boss: 0, crowd: 5).Crowd);
Check.Throws<ArgumentOutOfRangeException>(() => new RiskService(settings, boss: -1));
Check.Throws<ArgumentOutOfRangeException>(() => new RiskService(settings, crowd: settings.Maximum + 1));
Check.Throws<ArgumentException>(() => nextShift.RequireEvents("missing"));

RiskService outcome = balance.StartShift(settings, 0, boss: 10);
Check.Equal(new RiskChange(5, 0, "Казино втратило гроші в раунді."), RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 1, -10m)!);
Check.True(RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 1, -10m) is null);
Check.Equal(-4, RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 2, 10m)!.BossDelta);
Check.True(RoundRisk.ApplyRoundResult(outcome, balance.Outcome, 3, 0m) is null);
Check.True(RoundRisk.ApplyShiftEnd(outcome, balance.Outcome, metTarget: true) is null);
Check.Equal(15, RoundRisk.ApplyShiftEnd(outcome, balance.Outcome, metTarget: false)!.BossDelta);
Console.WriteLine("PASS: checkpoint risk scales, shift transition and round results");

var plannedShift = new ShiftRiskPlan(new RoundRiskPlan[]
{
    new(10m, "failed-swap"), new(5m), new(-5m), new(10m, "magnet-overheat"), new(5m), new(5m)
}, MetTarget: true);
var audit = ShiftRiskAudit.Run(settings, balance, thresholds, new[] { plannedShift, plannedShift, plannedShift });
Check.Equal(ShiftCount, audit.Count);
Check.True(audit.All(result => result.StayedBelowCritical && result.FinalCrowd < result.PeakCrowd));
Check.Equal(12, audit[0].FinalCrowd);
Check.Equal(0, audit[1].StartCrowd);
Check.True(audit[2].PeakCrowd > audit[0].PeakCrowd);
Console.WriteLine("PASS: three-shift risk audit carries scales between shifts");

const int Seeds = 2000;
var careful = RunCampaigns(exposurePercent: 10, lossPercent: 35, missPercent: 10);
var careless = RunCampaigns(exposurePercent: 90, lossPercent: 35, missPercent: 10);
var losing = RunCampaigns(exposurePercent: 0, lossPercent: 90, missPercent: 100);
Check.Equal(careful, RunCampaigns(exposurePercent: 10, lossPercent: 35, missPercent: 10));
Check.True(careful.Critical <= Seeds / 100);
Check.True(careless.Crowd > careful.Crowd + 25 && careless.Critical > Seeds / 10);
Check.True(losing.Boss > careful.Boss + 25);
Console.WriteLine($"PASS: {Seeds} seeded campaigns, average peaks boss/crowd: careful {careful.Boss:0.0}/{careful.Crowd:0.0}, "
    + $"careless {careless.Boss:0.0}/{careless.Crowd:0.0}, losing {losing.Boss:0.0}/{losing.Crowd:0.0}; "
    + $"critical {careful.Critical}/{careless.Critical}/{losing.Critical}");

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

// Без нечутливості до регістру, як читає конфіги FirstTable.
static T Load<T>(string file) =>
    JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", file)))
    ?? throw new InvalidOperationException($"Empty configuration: {file}");
