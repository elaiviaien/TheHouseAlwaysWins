using House.Core;
using House.Core.Modes;

namespace House.Clients;

public sealed record GuestDiceBet(int Stake, bool DoubleBet);

public static class GuestTableBets
{
    private static readonly RouletteBetType[] StandardRouletteTypes =
    {
        RouletteBetType.Red,
        RouletteBetType.Black,
        RouletteBetType.Odd,
        RouletteBetType.Even,
        RouletteBetType.FirstDozen,
        RouletteBetType.SecondDozen,
        RouletteBetType.ThirdDozen,
        RouletteBetType.Number
    };

    public static RouletteBet ChooseRouletteBet(GuestSettings settings, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        int stake = settings.MinimumStake + random.NextInt(settings.MaximumStake - settings.MinimumStake + 1);
        RouletteBetType type = StandardRouletteTypes[random.NextInt(StandardRouletteTypes.Length)];
        int number = type == RouletteBetType.Number ? random.NextInt(37) : 0;
        return new RouletteBet(type, number, stake);
    }

    public static GuestDiceBet ChooseDiceBet(GuestSettings settings, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        int stake = settings.MinimumStake + random.NextInt(settings.MaximumStake - settings.MinimumStake + 1);
        bool doubleBet = random.NextInt(4) == 0;
        return new GuestDiceBet(stake, doubleBet);
    }
}
