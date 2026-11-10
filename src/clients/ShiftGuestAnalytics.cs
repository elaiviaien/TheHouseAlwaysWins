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
            GuestSettings profile = roster.ForShift(shift);
            var guest = new RegularClient(profile);
            decimal totalStake = 0m;
            decimal minStake = decimal.MaxValue;
            decimal maxStake = decimal.MinValue;

            for (int round = 0; round < roundsPerShift; round++)
            {
                decimal stake = guest.ChooseStake(random);
                totalStake += stake;
                minStake = Math.Min(minStake, stake);
                maxStake = Math.Max(maxStake, stake);

                bool trickSuccess = random.NextInt(100) < 65;
                luck.RecordDealerMinigame(trickSuccess);
                ShiftBalanceRules.ApplyRoundEquilibrium(luck, balance);
            }

            results.Add(new ShiftGuestSample(
                shift,
                decimal.Round(totalStake / roundsPerShift, 2),
                minStake,
                maxStake,
                luck.DealerLuck,
                luck.ClientLuck));

            ShiftBalanceRules.ApplyShiftTransition(luck, balance);
        }

        return results.AsReadOnly();
    }
}
