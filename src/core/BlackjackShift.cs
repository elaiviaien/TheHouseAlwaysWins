namespace House.Core;

public sealed record ShiftSettings(int RoundLimit, decimal ProfitTarget, int GuestCount);

public sealed record RoundResult(int Number, IReadOnlyList<Settlement> Payouts, decimal CasinoProfit);

public sealed class BlackjackShift
{
    private readonly IRandom _random;

    public BlackjackShift(ShiftSettings settings, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.RoundLimit < 1 || settings.ProfitTarget < 0 || settings.GuestCount is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(settings));
        Settings = settings;
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public ShiftSettings Settings { get; }
    public int CompletedRounds { get; private set; }
    public decimal Profit { get; private set; }
    public bool Finished => CompletedRounds == Settings.RoundLimit;
    public bool MetTarget => Finished && Profit >= Settings.ProfitTarget;
    public BlackjackRound? CurrentRound { get; private set; }

    public BlackjackRound StartRound()
    {
        if (Finished || CurrentRound is { Phase: not RoundPhase.Reaction })
            throw new InvalidOperationException("A new round is unavailable.");
        CurrentRound = new BlackjackRound(_random, Settings.GuestCount);
        return CurrentRound;
    }

    public RoundResult FinishRound()
    {
        var round = CurrentRound ?? throw new InvalidOperationException("Start a round first.");
        IReadOnlyList<Settlement> payouts = round.Settle();
        decimal profit = payouts.Sum(result => result.CasinoProfit);
        Profit += profit;
        CompletedRounds++;
        return new RoundResult(CompletedRounds, payouts, profit);
    }
}
