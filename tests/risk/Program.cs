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
