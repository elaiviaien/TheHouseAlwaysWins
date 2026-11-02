namespace House.Core;

public sealed record PhysicalRewardRules(
    decimal BaseTips,
    decimal MaximumTipsPerShift,
    decimal MaximumTipsPerRound,
    int MaximumRewardedOperationsPerRound,
    int MaximumStreak,
    int MinimumQuality)
{
    public void Validate()
    {
        if (BaseTips < 0 || MaximumTipsPerShift < 0 || MaximumTipsPerRound < 0 || MaximumTipsPerRound > MaximumTipsPerShift
            || new[] { BaseTips, MaximumTipsPerShift, MaximumTipsPerRound }.Any(value => value != decimal.Round(value, 2))
            || MaximumRewardedOperationsPerRound < 1 || MaximumStreak < 1 || MinimumQuality is < 0 or > 100)
            throw new InvalidDataException("Invalid physical reward limits.");
    }
}

public sealed record PhysicalOperationReceipt(
    string Id,
    int RoundId,
    CasinoGameType Game,
    bool Committed,
    bool Exposed,
    int Quality);

public sealed record PhysicalOperationReward(
    string Id,
    bool QuietSuccess,
    int Streak,
    decimal Multiplier,
    decimal Tips,
    decimal RemainingShiftTips,
    string Cause);

public sealed class PhysicalOperationRewards
{
    private readonly DealerLedger _ledger;
    private readonly EconomySettings _economy;
    private readonly LuckState _luck;
    private readonly PhysicalRewardRules _rules;
    private readonly Dictionary<string, (PhysicalOperationReceipt Receipt, PhysicalOperationReward Reward)> _resolved = new();
    private readonly Dictionary<int, (int Count, decimal Tips)> _rounds = new();
    private decimal _paidTips;

    public PhysicalOperationRewards(
        DealerLedger ledger,
        EconomySettings economy,
        LuckState luck,
        PhysicalRewardRules rules)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(economy);
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        _ledger = ledger;
        _economy = economy;
        _luck = luck;
        _rules = rules;
    }

    public decimal PaidTips => _paidTips;

    public PhysicalOperationReward Resolve(PhysicalOperationReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        if (string.IsNullOrWhiteSpace(receipt.Id) || receipt.RoundId < 1 || !Enum.IsDefined(receipt.Game)
            || !receipt.Committed || receipt.Quality is < 0 or > 100)
            throw new ArgumentException("Rewards need a real committed operation.");

        if (_resolved.TryGetValue(receipt.Id, out var previous))
        {
            if (previous.Receipt != receipt)
                throw new InvalidOperationException("Conflicting physical reward identity.");
            return previous.Reward;
        }

        bool quiet = !receipt.Exposed && receipt.Quality >= _rules.MinimumQuality;
        LuckSnapshot next = _luck.PreviewPhysicalOperation(quiet, _rules.MaximumStreak);
        var round = _rounds.GetValueOrDefault(receipt.RoundId);
        decimal amount = quiet && round.Count < _rules.MaximumRewardedOperationsPerRound
            ? decimal.Round(_rules.BaseTips * next.Multiplier, 2, MidpointRounding.ToZero)
            : 0m;

        amount = Math.Max(0m, Math.Min(amount, Math.Min(_rules.MaximumTipsPerRound - round.Tips, _rules.MaximumTipsPerShift - _paidTips)));
        var reward = new PhysicalOperationReward(
            receipt.Id,
            quiet,
            next.Streak,
            next.Multiplier,
            amount,
            _rules.MaximumTipsPerShift - _paidTips - amount,
            next.LastReason + (amount > 0 ? $" Чайові +{amount:0.##}." : " Нових чайових немає."));

        _resolved.Add(receipt.Id, (receipt, reward));
        _rounds[receipt.RoundId] = (
            round.Count < _rules.MaximumRewardedOperationsPerRound ? round.Count + 1 : round.Count,
            round.Tips + amount);
        _paidTips += amount;
        _luck.RecordPhysicalOperation(quiet, _rules.MaximumStreak);
        if (amount > 0)
            _ledger.RecordTip(amount, _economy, $"Тихий трюк ({receipt.Game}, раунд {receipt.RoundId}).");

        return reward;
    }
}
