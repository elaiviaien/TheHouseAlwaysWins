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
    public static IReadOnlyList<ShiftGuestSample> SimulateThreeShifts(
        ShiftGuestRoster roster,
        LuckConfig luckConfig,
        ShiftBalanceSettings balance,
        IRandom random,
        int roundsPerShift = 6)
    {
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(luckConfig);
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(random);
        if (roundsPerShift < 1)
            throw new ArgumentOutOfRangeException(nameof(roundsPerShift));

        var luck = new LuckState(luckConfig);
        var results = new List<ShiftGuestSample>(3);

        for (int shift = 0; shift < 3; shift++)
        {
            RegularClient[] guests = roster.ForShift(shift).Guests
                .Select(guest => new RegularClient(guest.ToSettings()))
                .ToArray();
            var stakes = new List<decimal>(roundsPerShift * guests.Length);

            for (int round = 0; round < roundsPerShift; round++)
            {
                foreach (RegularClient guest in guests)
                    stakes.Add(guest.ChooseStake(random));

                bool trickSuccess = random.NextInt(100) < 65;
                luck.RecordDealerMinigame(trickSuccess);
                ShiftBalanceRules.ApplyRoundEquilibrium(luck, balance);
            }

            results.Add(new ShiftGuestSample(
                shift,
                decimal.Round(stakes.Average(), 2),
                stakes.Min(),
                stakes.Max(),
                luck.DealerLuck,
                luck.ClientLuck));

            ShiftBalanceRules.ApplyShiftTransition(luck, balance);
        }

        return results.AsReadOnly();
    }
}
