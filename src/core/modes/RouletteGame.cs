namespace House.Core.Modes;

public enum RouletteBetType { Number, Red, Black, Odd, Even, Low, High, FirstDozen, SecondDozen, ThirdDozen }
public sealed record RouletteBet(RouletteBetType Type, int Number, int Stake);
public sealed record RouletteResult(int Number, int Staked, int Returned, int Profit);

public sealed class RouletteGame
{
    public static readonly IReadOnlyList<int> Wheel = Array.AsReadOnly(new[]
        { 0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10,
          5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26 });
    private static readonly HashSet<int> RedNumbers = new() { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };
    private readonly IRandom _random;
    private readonly List<RouletteBet> _bets = new();
    public IReadOnlyList<RouletteBet> Bets => _bets.AsReadOnly();
    public int Bankroll { get; private set; }
    public RouletteResult? Result { get; private set; }
    public int Available => Bankroll - _bets.Sum(bet => bet.Stake);
    private int? _steered;
    public LuckState? Luck { get; set; }

    private int ApplyLuckBias(int fallback)
    {
        if (Luck is null || !Luck.ShouldTriggerLuckBias(_random)) return fallback;
        bool favorHouse = Luck.NetAdvantage > 0;
        int bestPocket = fallback;
        int bestPayout = ReturnForAll(fallback);
        for (int candidate = 0; candidate <= 36; candidate++)
        {
            int payout = ReturnForAll(candidate);
            if (favorHouse && payout < bestPayout || !favorHouse && payout > bestPayout)
            {
                bestPayout = payout;
                bestPocket = candidate;
            }
        }
        return bestPocket;
    }

    private int ReturnForAll(int pocket) => _bets.Sum(bet => ReturnFor(bet, pocket));

    public void SteerNextSpin(int number)
    {
        if (Result is not null || _steered is not null || number is < 0 or > 36)
            throw new InvalidOperationException("The wheel cannot be steered now.");
        _steered = number;
    }

    public RouletteGame(IRandom random, int bank)
    {
        if (bank <= 0) throw new ArgumentOutOfRangeException(nameof(bank));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        Bankroll = bank;
    }

    public static bool IsRed(int number) => RedNumbers.Contains(number);

    public void AddBet(RouletteBetType type, int stake, int number = 0)
    {
        if (Result is not null || !Enum.IsDefined(type) || stake <= 0 || stake > Available
            || type == RouletteBetType.Number && (number < 0 || number > 36))
            throw new InvalidOperationException("Invalid roulette bet or insufficient chips.");
        _bets.Add(new(type, number, stake));
    }

    public void ClearBets()
    {
        if (Result is not null) throw new InvalidOperationException("Spin has already settled.");
        _bets.Clear();
    }

    public RouletteResult Spin()
    {
        if (Result is not null || _bets.Count == 0) throw new InvalidOperationException("Place bets before a single spin.");
        int number = _random.NextInt(37);
        if (number < 0 || number > 36) throw new InvalidOperationException("Invalid random pocket.");
        number = _steered ?? ApplyLuckBias(number);
        int stake = _bets.Sum(bet => bet.Stake);
        int returned = _bets.Sum(bet => ReturnFor(bet, number));
        Bankroll = checked(Bankroll - stake + returned);
        Result = new(number, stake, returned, returned - stake);
        return Result;
    }

    public void NextSpin()
    {
        if (Result is null) throw new InvalidOperationException("Finish the spin first.");
        _bets.Clear();
        Result = null;
        _steered = null;
    }

    public static int ReturnFor(RouletteBet bet, int number)
    {
        if (!Enum.IsDefined(bet.Type) || bet.Stake <= 0 || number < 0 || number > 36
            || bet.Type == RouletteBetType.Number && (bet.Number < 0 || bet.Number > 36))
            throw new ArgumentException("Invalid roulette settlement.");
        bool win = bet.Type switch
        {
            RouletteBetType.Number => number == bet.Number,
            RouletteBetType.Red => number != 0 && IsRed(number),
            RouletteBetType.Black => number != 0 && !IsRed(number),
            RouletteBetType.Odd => number != 0 && number % 2 == 1,
            RouletteBetType.Even => number != 0 && number % 2 == 0,
            RouletteBetType.Low => number is >= 1 and <= 18,
            RouletteBetType.High => number is >= 19 and <= 36,
            RouletteBetType.FirstDozen => number is >= 1 and <= 12,
            RouletteBetType.SecondDozen => number is >= 13 and <= 24,
            RouletteBetType.ThirdDozen => number is >= 25 and <= 36,
            _ => false
        };
        int multiplier = bet.Type == RouletteBetType.Number ? 36
            : bet.Type is RouletteBetType.FirstDozen or RouletteBetType.SecondDozen or RouletteBetType.ThirdDozen ? 3 : 2;
        return win ? checked(bet.Stake * multiplier) : 0;
    }
}
