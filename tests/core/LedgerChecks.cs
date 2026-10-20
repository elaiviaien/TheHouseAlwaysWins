using House.Core;

namespace House.Core.Checks;

internal static class LedgerChecks
{
    public static void ReconcilesSalaryBonusTipsAndExpenses()
    {
        var economy = new EconomySettings(40m, 0.10m, 25m);
        var ledger = new DealerLedger(openingBalance: 10m);
        ledger.RecordShiftPay(casinoProfit: 120m, metTarget: true, economy);
        ledger.RecordTip(15m, economy, "Чайові за тиху гру.");
        ledger.RecordTip(20m, economy, "Додаткові чайові обмежені лімітом зміни.");
        ledger.RecordExpense(5m, "Особисті витрати.");

        MoneyReport report = ledger.BuildReport();
        Check.Equal(10m, report.OpeningWallet);
        Check.Equal(82m, report.ClosingWallet);
        Check.Equal(report.ClosingWallet, report.ReconciledWallet);
        Check.Equal(77m, report.Earned);
        Check.Equal(5m, report.Spent);
    }
}
