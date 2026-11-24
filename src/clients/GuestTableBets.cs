using House.Core;
using House.Core.Modes;

namespace House.Clients;

public sealed record GuestDiceBet(int Stake, bool DoubleBet);

public static class GuestTableBets
{
    public static RouletteBet ChooseRouletteBet(GuestSettings guest, TableBetSettings bets, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(guest);
        ArgumentNullException.ThrowIfNull(bets);
        ArgumentNullException.ThrowIfNull(random);
        bets.Validate();

        int stake = guest.PickStake(random);
        RouletteBetType type = PickType(bets.RouletteWeights, random);
        int number = type == RouletteBetType.Number ? CheckedRandom.Next(random, RouletteGame.Wheel.Count) : 0;
        return new RouletteBet(type, number, stake);
    }

    public static GuestDiceBet ChooseDiceBet(GuestSettings guest, TableBetSettings bets, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(guest);
        ArgumentNullException.ThrowIfNull(bets);
        ArgumentNullException.ThrowIfNull(random);
        bets.Validate();

        int stake = guest.PickStake(random);
        bool doubleBet = CheckedRandom.Next(random, 100) < bets.DiceDoublePercent;
        return new GuestDiceBet(stake, doubleBet);
    }

    private static RouletteBetType PickType(RouletteBetWeight[] weights, IRandom random)
    {
        int roll = CheckedRandom.Next(random, weights.Sum(entry => entry.Weight));
        int index = 0;
        while (roll >= weights[index].Weight)
            roll -= weights[index++].Weight;
        return weights[index].BetType;
    }
}
