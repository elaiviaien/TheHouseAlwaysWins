using House.Clients;

namespace House.Table;

internal static class DiceTableOdds
{
    public static decimal Returned(GuestDiceBet bet, int first, int second)
    {
        if (bet.DoubleBet)
            return first == second ? bet.Stake * 4m : 0m;

        return (first + second) switch
        {
            7 or 11 => bet.Stake * 2m,
            2 or 3 or 12 => 0m,
            _ => bet.Stake
        };
    }

    public static decimal ExpectedProfit(IEnumerable<GuestDiceBet> bets, IReadOnlyList<int> leftWeights)
    {
        decimal total = 0;
        foreach (GuestDiceBet bet in bets)
        {
            for (int first = 1; first <= 6; first++)
            {
                for (int second = 1; second <= 6; second++)
                    total += (bet.Stake - Returned(bet, first, second)) * leftWeights[first - 1];
            }
        }
        return total / (6m * leftWeights.Sum());
    }
}
