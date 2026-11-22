namespace House.Clients;

public sealed record TableBetSettings(int DiceDoublePercent, RouletteBetWeight[] RouletteWeights)
{
    public void Validate()
    {
        if (DiceDoublePercent is < 0 or > 100 || RouletteWeights is null || RouletteWeights.Length == 0
            || RouletteWeights.Any(entry => entry is null || entry.Weight <= 0)
            || RouletteWeights.Select(entry => entry.BetType).Distinct().Count() != RouletteWeights.Length)
            throw new ArgumentException("Invalid table bet settings.");
    }
}
