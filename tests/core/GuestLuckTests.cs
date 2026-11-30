using House.Core;

namespace House.Core.Checks;

public class GuestLuckTests
{
    [Fact]
    public void EachGuestKeepsOwnLuck()
    {
        var luck = new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3), guestCount: 2);
        Assert.Equal(2, luck.GuestCount);
        Assert.True(luck.GuestLuck.SequenceEqual(new[] { 50, 50 }));

        luck.ApplyGuestModifier(1, -10, "Тест: гостю 2 не щастить.");
        Assert.Equal(50, luck.LuckOfGuest(0));
        Assert.Equal(40, luck.LuckOfGuest(1));
        Assert.Equal(45, luck.ClientLuck);
        Assert.Equal(5, luck.NetAdvantage);

        luck.RecordDealerMinigame(success: true);
        Assert.True(luck.GuestLuck.SequenceEqual(new[] { 44, 34 }));
        Assert.True(luck.Snapshot().GuestLuck.SequenceEqual(luck.GuestLuck));

        luck.ApplyGuestModifiers(0, new[] { 60, -40 }, "Тест: межі шкали.");
        Assert.True(luck.GuestLuck.SequenceEqual(new[] { 100, 0 }));

        luck.SeatGuests(3, "Тест: за стіл сів третій гість.");
        Assert.True(luck.GuestLuck.SequenceEqual(new[] { 100, 0, 50 }));
        luck.SeatGuests(1, "Тест: за столом лишився один гість.");
        Assert.True(luck.GuestLuck.SequenceEqual(new[] { 100 }));

        Assert.Throws<ArgumentOutOfRangeException>(() => luck.LuckOfGuest(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => luck.ApplyGuestModifier(-1, 1, "Тест."));
        Assert.ThrowsAny<ArgumentException>(() => luck.ApplyGuestModifiers(0, new[] { 1, 2 }, "Тест."));
        Assert.ThrowsAny<ArgumentException>(() => luck.ApplyGuestModifier(0, 1, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3), guestCount: 0));
    }
}
