namespace House.Core;

public enum MoneySource { Salary, Bonus, Tips, Expense }

public sealed record EconomySettings(decimal BaseSalary, decimal ProfitBonusRate, decimal MaximumTipsPerShift);
public sealed record MoneyLedgerEntry(MoneySource Source, decimal WalletDelta, decimal HouseDelta, string Reason);
public sealed record MoneySourceTotal(MoneySource Source, decimal WalletDelta, decimal HouseDelta, int Entries);

public sealed record MoneyReport(
    decimal OpeningWallet,
    decimal ClosingWallet,
    decimal Earned,
    decimal Spent,
    IReadOnlyList<MoneySourceTotal> Sources)
{
    public decimal WalletChange => ClosingWallet - OpeningWallet;
    public decimal ReconciledWallet => OpeningWallet + Earned - Spent;

    public static MoneyReport Create(decimal openingWallet, decimal closingWallet, IReadOnlyList<MoneyLedgerEntry> ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (openingWallet < 0 || closingWallet < 0 || openingWallet + ledger.Sum(entry => entry.WalletDelta) != closingWallet)
            throw new InvalidOperationException("Money report does not reconcile with the wallet.");

        MoneySourceTotal[] sources = ledger
            .GroupBy(entry => entry.Source)
            .OrderBy(group => group.Key)
            .Select(group => new MoneySourceTotal(
                group.Key,
                group.Sum(entry => entry.WalletDelta),
                group.Sum(entry => entry.HouseDelta),
                group.Count()))
            .ToArray();

        decimal earned = ledger.Where(entry => entry.WalletDelta > 0).Sum(entry => entry.WalletDelta);
        decimal spent = -ledger.Where(entry => entry.WalletDelta < 0).Sum(entry => entry.WalletDelta);
        return new(openingWallet, closingWallet, earned, spent, Array.AsReadOnly(sources));
    }
}

public sealed class DealerLedger
{
    private readonly List<MoneyLedgerEntry> _entries = new();
    private readonly decimal _openingBalance;

    public DealerLedger(decimal openingBalance = 0m)
    {
        if (openingBalance < 0)
            throw new ArgumentOutOfRangeException(nameof(openingBalance));
        _openingBalance = openingBalance;
        Balance = openingBalance;
    }

    public decimal Balance { get; private set; }
    public IReadOnlyList<MoneyLedgerEntry> Entries => _entries.AsReadOnly();

    public void RecordShiftPay(decimal casinoProfit, bool metTarget, EconomySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Add(MoneySource.Salary, settings.BaseSalary, 0m, "Базова зарплата за зміну.");
        if (metTarget && casinoProfit > 0)
        {
            decimal bonus = Math.Round(casinoProfit * settings.ProfitBonusRate, 2, MidpointRounding.AwayFromZero);
            if (bonus > 0)
                Add(MoneySource.Bonus, bonus, 0m, "Бонус за виконання плану прибутку.");
        }
    }

    public void RecordTip(decimal amount, EconomySettings settings, string reason)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        decimal alreadyTipped = _entries.Where(e => e.Source == MoneySource.Tips).Sum(e => e.WalletDelta);
        decimal allowed = Math.Min(amount, Math.Max(0m, settings.MaximumTipsPerShift - alreadyTipped));
        if (allowed > 0)
            Add(MoneySource.Tips, allowed, 0m, reason);
    }

    public void RecordExpense(decimal amount, string reason)
    {
        if (amount <= 0 || amount > Balance)
            throw new ArgumentOutOfRangeException(nameof(amount));
        Add(MoneySource.Expense, -amount, 0m, reason);
    }

    public MoneyReport BuildReport() => MoneyReport.Create(_openingBalance, Balance, _entries);

    private void Add(MoneySource source, decimal walletDelta, decimal houseDelta, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Ledger entry requires a reason.", nameof(reason));
        Balance += walletDelta;
        _entries.Add(new MoneyLedgerEntry(source, walletDelta, houseDelta, reason));
    }
}
