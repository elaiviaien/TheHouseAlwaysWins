using House.Core;

namespace House.Core.Checks;

public class LedgerTests
{
    [Fact]
    public void ReconcilesSalaryBonusTipsAndExpenses()
    {
        var economy = new EconomySettings(40m, 0.10m, 25m);
        var ledger = new DealerLedger(openingBalance: 10m);
        ledger.RecordShiftPay(casinoProfit: 120m, metTarget: true, economy);
        ledger.RecordTip(15m, economy, "Чайові за тиху гру.");
        ledger.RecordTip(20m, economy, "Додаткові чайові обмежені лімітом зміни.");
        ledger.RecordExpense(5m, "Особисті витрати.");

        MoneyReport report = ledger.BuildReport();
        Assert.Equal(10m, report.OpeningWallet);
        Assert.Equal(82m, report.ClosingWallet);
        Assert.Equal(report.ClosingWallet, report.ReconciledWallet);
        Assert.Equal(77m, report.Earned);
        Assert.Equal(5m, report.Spent);
    }
}
