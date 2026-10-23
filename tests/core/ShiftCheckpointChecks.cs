using House.Core;

namespace House.Core.Checks;

internal static class ShiftCheckpointChecks
{
    public static void MultiShiftProgressionAndCheckpointRoundTrip()
    {
        var progression = new ShiftProgressionConfig(new[]
        {
            new ShiftSettings(6, 10m, 2),
            new ShiftSettings(6, 25m, 2),
            new ShiftSettings(8, 45m, 3)
        });
        Check.Equal(45m, progression.ForShift(2).ProfitTarget);
        Check.Equal(3, progression.ForShift(2).GuestCount);

        var checkpoint = new ShiftCheckpoint(
            ShiftIndex: 1,
            Seed: 42,
            CompletedRounds: 3,
            CasinoProfit: 18.5m,
            DealerBalance: 64m,
            DealerLuck: 58,
            ClientLuck: 44,
            BossAnger: 10,
            CrowdSuspicion: 15);

        string json = ShiftCheckpointStore.Serialize(checkpoint);
        Check.Equal(checkpoint, ShiftCheckpointStore.Deserialize(json));
    }
}
