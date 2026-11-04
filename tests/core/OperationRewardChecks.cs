using House.Core;

namespace House.Core.Checks;

internal static class OperationRewardChecks
{
    public static void CleanOperationTipsAndCaps()
    {
        var economy = new EconomySettings(BaseSalary: 20m, ProfitBonusRate: 0.15m, MaximumTipsPerShift: 12m);
        var ledger = new DealerLedger();
        var luck = new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3));
        var rules = new PhysicalRewardRules(1m, 12m, 3m, 1, 4, 50);
        var rewards = new PhysicalOperationRewards(ledger, economy, luck, rules);

        var r1 = rewards.Resolve(new PhysicalOperationReceipt("op-1", 1, CasinoGameType.Blackjack, true, false, 88));
        Check.True(r1.QuietSuccess && r1.Tips > 0m && r1.Streak == 1);

        // Idempotent replay of the same operation ID must not double-pay.
        var replay = rewards.Resolve(new PhysicalOperationReceipt("op-1", 1, CasinoGameType.Blackjack, true, false, 88));
        Check.Equal(r1.Tips, replay.Tips);
        Check.Equal(r1.Tips, rewards.PaidTips);

        // Second operation in the same round respects MaximumRewardedOperationsPerRound = 1.
        var r1Second = rewards.Resolve(new PhysicalOperationReceipt("op-1b", 1, CasinoGameType.Blackjack, true, false, 95));
        Check.Equal(0m, r1Second.Tips);

        // Exposed operation resets streak and pays zero tips.
        var exposed = rewards.Resolve(new PhysicalOperationReceipt("op-2", 2, CasinoGameType.Roulette, true, true, 90));
        Check.True(!exposed.QuietSuccess && exposed.Streak == 0 && exposed.Tips == 0m);
        Check.Equal(r1.Tips, ledger.Balance);
    }
}
