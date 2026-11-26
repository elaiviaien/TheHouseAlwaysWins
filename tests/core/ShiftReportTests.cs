using House.Core;

namespace House.Core.Checks;

public class ShiftReportTests
{
    [Fact]
    public void ThreeShiftSummaryAndCheckpoint()
    {
        var progression = new ShiftProgressionConfig(new[]
        {
            new ShiftSettings(5, 15m, 2),
            new ShiftSettings(6, 25m, 2),
            new ShiftSettings(7, 40m, 3)
        });
        var economy = new EconomySettings(BaseSalary: 20m, ProfitBonusRate: 0.10m, MaximumTipsPerShift: 12m);
        var ledger = new DealerLedger();
        var luck = new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3));
        var tracker = new DealerProgressTracker(progression);

        var s1 = tracker.CompleteCurrentShift(5, 20m, ledger, economy);
        Assert.True(s1.MetTarget && s1.DealerEarned == 22m);

        var checkpoint = tracker.CreateCheckpoint(seed: 19, ledger.Balance, luck, bossAnger: 5, crowdSuspicion: 12);
        string serialized = ShiftCheckpointStore.Serialize(checkpoint);
        ShiftCheckpoint restored = ShiftCheckpointStore.Deserialize(serialized);
        Assert.Equal(1, restored.ShiftIndex);
        Assert.Equal(ledger.Balance, restored.DealerBalance);

        var s2 = tracker.CompleteCurrentShift(6, 18m, ledger, economy);
        Assert.True(!s2.MetTarget && s2.DealerEarned == 20m);

        var s3 = tracker.CompleteCurrentShift(7, 50m, ledger, economy);
        Assert.True(s3.MetTarget && s3.DealerEarned == 25m);

        ThreeShiftSummary summary = tracker.BuildSummary();
        Assert.True(summary.CampaignComplete);
        Assert.Equal(3, summary.CompletedShifts);
        Assert.Equal(2, summary.PassedShifts);
        Assert.Equal(88m, summary.TotalCasinoProfit);
        Assert.Equal(67m, summary.TotalDealerEarned);
    }
}
