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
