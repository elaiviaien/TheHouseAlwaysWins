using House.Core;

namespace House.Core.Checks;

internal static class GuestLuckChecks
{
    public static void EachGuestKeepsOwnLuck()
    {
        var luck = new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3), guestCount: 2);
        Check.Equal(2, luck.GuestCount);
        Check.True(luck.GuestLuck.SequenceEqual(new[] { 50, 50 }));

        luck.ApplyGuestModifier(1, -10, "Тест: гостю 2 не щастить.");
        Check.Equal(50, luck.LuckOfGuest(0));
        Check.Equal(40, luck.LuckOfGuest(1));
        Check.Equal(45, luck.ClientLuck);
        Check.Equal(5, luck.NetAdvantage);

        luck.RecordDealerMinigame(success: true);
        Check.True(luck.GuestLuck.SequenceEqual(new[] { 44, 34 }));
        Check.True(luck.Snapshot().GuestLuck.SequenceEqual(luck.GuestLuck));

        luck.ApplyGuestModifiers(0, new[] { 60, -40 }, "Тест: межі шкали.");
        Check.True(luck.GuestLuck.SequenceEqual(new[] { 100, 0 }));

        luck.SeatGuests(3, "Тест: за стіл сів третій гість.");
        Check.True(luck.GuestLuck.SequenceEqual(new[] { 100, 0, 50 }));
        luck.SeatGuests(1, "Тест: за столом лишився один гість.");
        Check.True(luck.GuestLuck.SequenceEqual(new[] { 100 }));

        Check.Throws<ArgumentOutOfRangeException>(() => luck.LuckOfGuest(1));
        Check.Throws<ArgumentOutOfRangeException>(() => luck.ApplyGuestModifier(-1, 1, "Тест."));
        Check.Throws<ArgumentException>(() => luck.ApplyGuestModifiers(0, new[] { 1, 2 }, "Тест."));
        Check.Throws<ArgumentException>(() => luck.ApplyGuestModifier(0, 1, " "));
        Check.Throws<ArgumentOutOfRangeException>(() => new LuckState(new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3), guestCount: 0));
    }
}
