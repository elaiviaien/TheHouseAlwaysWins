namespace House.Core.Modes;

public sealed record DiceResult(int First, int Second, bool Bust, int Pending, int Secured);

public sealed class DiceGame
{
    private readonly IRandom _random;
    private readonly int _pointMultiplier;
    private (int First, int Second)? _loaded;
    private bool _loadUsed;
    public LuckState? Luck { get; set; }
    public int Attempt { get; private set; } = 1;
    public int Pending { get; private set; }
    public int Secured { get; private set; }
    public int Rolls { get; private set; }
    public bool Ended { get; private set; }
    public DiceResult? LastRoll { get; private set; }

    public DiceGame(IRandom random, int pointMultiplier)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
        if (pointMultiplier <= 0) throw new ArgumentOutOfRangeException(nameof(pointMultiplier));
        _pointMultiplier = pointMultiplier;
    }

    public DiceResult Roll()
    {
        if (Ended) throw new InvalidOperationException("Attempt is over.");
        int first = _random.NextInt(6) + 1;
        int second = _random.NextInt(6) + 1;
        if (first < 1 || first > 6 || second < 1 || second > 6) throw new InvalidOperationException("Invalid dice roll.");
        if (_loaded is { } loaded) { first = loaded.First; second = loaded.Second; _loaded = null; }
        else if (Luck is not null && Luck.ShouldTriggerLuckBias(_random))
        {
            if (Luck.NetAdvantage > 0)
            {
                // Перевага удачі дилера підштовхує кубики клієнта до "7 Out" (програшу гравця в користь казино).
                first = 3; second = 4;
            }
            else if (first + second == 7)
            {
                // Висока удача клієнта рятує його від "7 Out" і перетворює кидок на прибутковий дубль.
                first = 6; second = 6;
            }
        }
        Rolls++;
        bool bust = first + second == 7;
        Pending = bust ? 0 : checked(Pending + (first + second) * _pointMultiplier);
        Ended = bust;
        LastRoll = new(first, second, bust, Pending, Secured);
        return LastRoll;
    }

    public void Bank()
    {
        if (Ended || Pending <= 0) throw new InvalidOperationException("Nothing to bank.");
        Secured = checked(Secured + Pending);
        Pending = 0;
        Ended = true;
    }

    public void NextAttempt()
    {
        if (!Ended) throw new InvalidOperationException("Finish this attempt first.");
        Attempt++;
        Pending = 0;
        Rolls = 0;
        LastRoll = null;
        Ended = false;
        _loaded = null; _loadUsed = false;
    }

    public void LoadNextRoll(int first, int second)
    {
        if (Ended || _loadUsed || first is < 1 or > 6 || second is < 1 or > 6)
            throw new InvalidOperationException("Loaded dice are unavailable.");
        _loaded = (first, second); _loadUsed = true;
    }
}
