namespace House.Core;

public sealed record ShiftOutcomeRecord(
    int ShiftIndex,
    int CompletedRounds,
    decimal CasinoProfit,
    decimal ProfitTarget,
    bool MetTarget,
    decimal DealerEarned);

public sealed record ThreeShiftSummary(
    int CompletedShifts,
    int TotalShifts,
    int PassedShifts,
    decimal TotalCasinoProfit,
    decimal TotalDealerEarned,
    bool CampaignComplete,
    IReadOnlyList<ShiftOutcomeRecord> Shifts);

public sealed class DealerProgressTracker
{
    private readonly ShiftProgressionConfig _progression;
    private readonly List<ShiftOutcomeRecord> _completed = new();

    public DealerProgressTracker(ShiftProgressionConfig progression)
    {
        ArgumentNullException.ThrowIfNull(progression);
        if (progression.Shifts is null || progression.Shifts.Length == 0)
            throw new ArgumentException("Progression must define at least one shift.", nameof(progression));
        _progression = progression;
    }

    public int CurrentShiftIndex => _completed.Count;
    public bool IsFinished => _completed.Count >= _progression.Shifts.Length;

    public ShiftSettings CurrentShiftSettings() =>
        _progression.ForShift(Math.Min(CurrentShiftIndex, _progression.Shifts.Length - 1));

    public ShiftOutcomeRecord CompleteCurrentShift(
        int completedRounds,
        decimal casinoProfit,
        DealerLedger ledger,
        EconomySettings economy)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(economy);
        if (IsFinished)
            throw new InvalidOperationException("All configured shifts are already complete.");
        if (completedRounds < 0)
            throw new ArgumentOutOfRangeException(nameof(completedRounds));

        ShiftSettings settings = _progression.ForShift(CurrentShiftIndex);
        bool metTarget = casinoProfit >= settings.ProfitTarget;
        decimal balanceBefore = ledger.Balance;
        ledger.RecordShiftPay(casinoProfit, metTarget, economy);
        decimal earned = ledger.Balance - balanceBefore;

        var record = new ShiftOutcomeRecord(
            CurrentShiftIndex,
            completedRounds,
            casinoProfit,
            settings.ProfitTarget,
            metTarget,
            earned);
        _completed.Add(record);
        return record;
    }

    public ThreeShiftSummary BuildSummary()
    {
        int passed = _completed.Count(s => s.MetTarget);
        return new ThreeShiftSummary(
            _completed.Count,
            _progression.Shifts.Length,
            passed,
            _completed.Sum(s => s.CasinoProfit),
            _completed.Sum(s => s.DealerEarned),
            IsFinished,
            _completed.AsReadOnly());
    }

    public ShiftCheckpoint CreateCheckpoint(int seed, decimal dealerBalance, LuckState luck, int bossAnger, int crowdSuspicion)
    {
        ArgumentNullException.ThrowIfNull(luck);
        return new ShiftCheckpoint(
            CurrentShiftIndex,
            seed,
            0,
            _completed.Sum(s => s.CasinoProfit),
            dealerBalance,
            luck.DealerLuck,
            luck.ClientLuck,
            bossAnger,
            crowdSuspicion);
    }
}
