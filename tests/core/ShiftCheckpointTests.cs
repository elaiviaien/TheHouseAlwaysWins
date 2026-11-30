using House.Core;

namespace House.Core.Checks;

public class ShiftCheckpointTests
{
    [Fact]
    public void MultiShiftProgressionAndCheckpointRoundTrip()
    {
        var progression = new ShiftProgressionConfig(new[]
        {
            new ShiftSettings(6, 10m, 2),
            new ShiftSettings(6, 25m, 2),
            new ShiftSettings(8, 45m, 3)
        });
        Assert.Equal(45m, progression.ForShift(2).ProfitTarget);
        Assert.Equal(3, progression.ForShift(2).GuestCount);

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
        Assert.Equal(checkpoint, ShiftCheckpointStore.Deserialize(json));
        Assert.Throws<System.Text.Json.JsonException>(() => ShiftCheckpointStore.Deserialize("{}"));
        var individual = checkpoint with { GuestLuck = new[] { 38, 50 }, LuckGameUsed = false, TrickStreak = 2 };
        var restored = ShiftCheckpointStore.Deserialize(ShiftCheckpointStore.Serialize(individual));
        Assert.True(restored.GuestLuck!.SequenceEqual(individual.GuestLuck));
        Assert.True(restored.LuckGameUsed == false);
        var config = new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3);
        var luck = new LuckState(config, trickStreak: restored.TrickStreak);
        Assert.Equal(2, luck.Streak);
        Assert.Equal(2m, luck.Multiplier);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShiftCheckpointStore.Serialize(checkpoint with { TrickStreak = 4 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShiftCheckpointStore.Serialize(checkpoint with { GuestLuck = new[] { -1, 50 } }));
    }
}
