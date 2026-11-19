using House.Risk;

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

var alertCalm = RiskAlertEvaluator.Evaluate(tableRisk);
if (alertCalm.Overall != RiskAlertLevel.Calm)
    throw new InvalidOperationException("Crowd 37/100 should still be Calm before 40% threshold.");
tableRisk.Apply("magnet-overheat", "t4");
var alertCaution = RiskAlertEvaluator.Evaluate(tableRisk);
if (alertCaution.Overall != RiskAlertLevel.Caution)
    throw new InvalidOperationException("Crowd 51/100 must trigger Caution alert.");
tableRisk.Apply("magnet-overheat", "t5");
tableRisk.Apply("magnet-overheat", "t6");
var alertDanger = RiskAlertEvaluator.Evaluate(tableRisk);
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
var calmChange = tracker.RecordRound(recoveryRisk, 2, trickExposed: false);
if (calmChange?.CrowdDelta != -4 || recoveryRisk.Crowd != 8)
    throw new InvalidOperationException("Second clean round must reduce crowd suspicion by 4.");
var shiftRelief = tracker.RecordCleanShift(recoveryRisk, shiftIndex: 0, metTarget: true);
if (shiftRelief?.CrowdDelta != -6 || recoveryRisk.Crowd != 2)
    throw new InvalidOperationException("Clean shift relief must reduce crowd suspicion by 6.");
Console.WriteLine("PASS: clean-round risk recovery and shift relief");

var auditSettings = new RiskSettings(100, new()
{
    ["failed-swap"] = new RiskEvent(0, 12, "Підміну карти помітили за столом."),
    ["magnet-overheat"] = new RiskEvent(0, 14, "Перегрів магніту привернув увагу за колесом рулетки."),
    ["missed-target"] = new RiskEvent(15, 0, "План зміни не виконано."),
    ["clean-round-calm"] = new RiskEvent(0, -4, "Серія чистих раундів заспокоїла гостей."),
    ["clean-shift-relief"] = new RiskEvent(-8, -6, "Спокійна зміна знизила напругу боса й залу.")
});
var audit = ShiftRiskAudit.RunStandardShiftAudit(
    auditSettings,
    new RiskRecoveryConfig(2, "clean-round-calm", "clean-shift-relief"),
    new (int, string?)[] { (1, "failed-swap"), (2, null), (3, null), (4, "magnet-overheat"), (5, null), (6, null) },
    metTarget: true);
if (!audit.StayedBelowCritical || audit.FinalCrowd >= audit.PeakCrowd)
    throw new InvalidOperationException("Balanced shift audit must stay below critical and recover crowd suspicion.");
Console.WriteLine("PASS: shift risk balance audit invariants");

var shippedRisk = new RiskService(Load<RiskSettings>("first-shift.json"));
shippedRisk.Apply("failed-swap", "shipped-swap");
var shippedTracker = new RiskRecoveryTracker(Load<RiskRecoveryConfig>("shift-balance.json"));
shippedTracker.RecordRound(shippedRisk, 1, trickExposed: false);
if (shippedTracker.RecordRound(shippedRisk, 2, trickExposed: false)?.CrowdDelta != -4
    || shippedTracker.RecordCleanShift(shippedRisk, 0, metTarget: true)?.CrowdDelta != -6 || shippedRisk.Crowd != 2)
    throw new InvalidOperationException("Shipped risk configs must load case-sensitively and contain every recovery event.");
Console.WriteLine("PASS: shipped risk configs drive clean-round recovery");

// Без нечутливості до регістру, як читає конфіги FirstTable.
static T Load<T>(string file) =>
    System.Text.Json.JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", file)))
    ?? throw new InvalidOperationException($"Empty configuration: {file}");
