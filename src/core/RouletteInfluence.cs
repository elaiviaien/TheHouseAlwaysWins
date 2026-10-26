using House.Core.Modes;

namespace House.Core;

public sealed record RouletteInfluenceRules(int BaseWeight, int[] AddedWeights, int MaximumRadius)
{
    public void Validate()
    {
        if (BaseWeight <= 0 || AddedWeights is null || AddedWeights.Length == 0 || MaximumRadius is < 0 or > 18
            || AddedWeights.Any(weight => weight <= 0) || !AddedWeights.SequenceEqual(AddedWeights.Order()))
            throw new InvalidDataException("Invalid bounded wheel influence.");
        _ = checked(37 * BaseWeight + (MaximumRadius * 2 + 1) * AddedWeights.Max());
    }
}

public sealed record RoulettePocketPreview(int Number, int Weight, decimal Probability, int ExpectedPayout);

public sealed record RouletteInfluencePreview(
    bool Legal,
    string Reason,
    IReadOnlyList<RoulettePocketPreview> Pockets,
    decimal TargetProbability,
    decimal ExpectedHouseProfit);

public sealed class RouletteInfluencePlanner
{
    private readonly RouletteInfluenceRules _rules;

    public RouletteInfluencePlanner(RouletteInfluenceRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        _rules = rules with { AddedWeights = rules.AddedWeights.ToArray() };
    }

    public static int[] TargetPockets(int center, int radius)
    {
        if (center is < 0 or > 36 || radius is < 0 or > 18)
            throw new ArgumentOutOfRangeException(nameof(center));
        int index = RouletteGame.Wheel.ToList().IndexOf(center);
        return Enumerable.Range(-radius, radius * 2 + 1)
            .Select(offset => RouletteGame.Wheel[(index + offset + 37) % 37])
            .ToArray();
    }

    public RouletteInfluencePreview Preview(IReadOnlyList<RouletteBet> bets, int center, int radius, int strength)
    {
        ArgumentNullException.ThrowIfNull(bets);
        if (bets.Count == 0)
            return new(false, "Спочатку прийміть ставки за колесом.", Array.Empty<RoulettePocketPreview>(), 0m, 0m);
        if (center is < 0 or > 36 || radius < 0 || radius > _rules.MaximumRadius
            || strength < 1 || strength > _rules.AddedWeights.Length)
            return new(false, "Неприпустимий сектор або сила магнітного імпульсу.", Array.Empty<RoulettePocketPreview>(), 0m, 0m);

        int[] targets = TargetPockets(center, radius);
        int[] weights = Enumerable.Range(0, 37)
            .Select(number => _rules.BaseWeight + (targets.Contains(number) ? _rules.AddedWeights[strength - 1] : 0))
            .ToArray();
        int totalWeight = weights.Sum();
        int totalStaked = bets.Sum(bet => bet.Stake);

        RoulettePocketPreview[] pockets = Enumerable.Range(0, 37).Select(number =>
        {
            int payout = bets.Sum(bet => RouletteGame.ReturnFor(bet, number));
            return new RoulettePocketPreview(number, weights[number], (decimal)weights[number] / totalWeight, payout);
        }).ToArray();

        decimal targetProbability = pockets.Where(p => targets.Contains(p.Number)).Sum(p => p.Probability);
        decimal expectedHouseProfit = pockets.Sum(p => (totalStaked - p.ExpectedPayout) * p.Probability);
        return new(
            true,
            "Вплив збільшує ваги обраного сектора лише на цьому обертанні; інші числа залишаються можливими.",
            Array.AsReadOnly(pockets),
            targetProbability,
            expectedHouseProfit);
    }

    public int PickWeightedPocket(RouletteInfluencePreview preview, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(random);
        if (!preview.Legal || preview.Pockets.Count != 37)
            throw new InvalidOperationException("Cannot sample pocket from an invalid wheel influence preview.");

        int totalWeight = preview.Pockets.Sum(p => p.Weight);
        int roll = random.NextInt(totalWeight);
        int cumulative = 0;
        foreach (RoulettePocketPreview pocket in preview.Pockets)
        {
            cumulative += pocket.Weight;
            if (roll < cumulative)
                return pocket.Number;
        }
        return preview.Pockets[^1].Number;
    }
}
