using House.Core;

namespace House.Clients;

public sealed record ShiftGuestSample(
    int ShiftIndex,
    decimal AverageStake,
    decimal MinStakeSeen,
    decimal MaxStakeSeen,
    int EndingDealerLuck,
    int EndingClientLuck);

public static class ShiftGuestAnalytics
{
    public static IReadOnlyList<ShiftGuestSample> SimulateShifts(
        ShiftGuestRoster roster,
        LuckConfig luckConfig,
        ShiftLuckBalance balance,
        ShiftSimulationSettings simulation,
        IRandom random)
    {
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(luckConfig);
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(random);
        simulation.Validate();

        var luck = new LuckState(luckConfig, guestCount: roster.ForShift(0).Guests.Length);
        int shifts = simulation.TrickSuccessPercents.Length;
        var results = new List<ShiftGuestSample>(shifts);

        for (int shift = 0; shift < shifts; shift++)
        {
            ShiftBalanceSettings settings = balance.ForShift(shift);
            ShiftGuests table = roster.ForShift(shift);
            if (shift > 0)
            {
                luck.SeatGuests(table.Guests.Length, $"Зміна «{table.Name}»: гості займають місця.");
                ShiftBalanceRules.ApplyShiftTransition(luck, settings);
            }

            RegularClient[] guests = table.Guests
                .Select(guest => new RegularClient(guest.ToSettings()))
                .ToArray();
            var stakes = new List<decimal>(simulation.RoundsPerShift * guests.Length);

            for (int round = 0; round < simulation.RoundsPerShift; round++)
            {
                foreach (RegularClient guest in guests)
                    stakes.Add(guest.ChooseStake(random));

                bool success = CheckedRandom.Next(random, 100) < simulation.TrickSuccessPercents[shift];
                luck.RecordDealerMinigame(success);
                ShiftBalanceRules.ApplyRoundEquilibrium(luck, settings);
            }

            results.Add(new ShiftGuestSample(
                shift,
                decimal.Round(stakes.Average(), 2),
                stakes.Min(),
                stakes.Max(),
                luck.DealerLuck,
                luck.ClientLuck));
        }

        return results.AsReadOnly();
    }
}
