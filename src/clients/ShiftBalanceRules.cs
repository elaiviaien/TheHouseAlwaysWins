using House.Core;

namespace House.Clients;

public sealed record ShiftBalanceSettings(
    int RoundDealerDecay,
    int RoundClientRecovery,
    int EquilibriumLuck,
    int ShiftLuckCarryoverPercent)
{
    public void Validate()
    {
        if (RoundDealerDecay < 0 || RoundClientRecovery < 0
            || EquilibriumLuck is < 0 or > 100
            || ShiftLuckCarryoverPercent is < 0 or > 100)
            throw new ArgumentException("Invalid shift balance settings.");
    }
}

public static class ShiftBalanceRules
{
    public static LuckSnapshot ApplyRoundEquilibrium(LuckState luck, ShiftBalanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        int dealerDelta = MoveToward(luck.DealerLuck, settings.EquilibriumLuck, settings.RoundDealerDecay);
        int[] guestDeltas = luck.GuestLuck
            .Select(guest => MoveToward(guest, settings.EquilibriumLuck, settings.RoundClientRecovery))
            .ToArray();
        if (dealerDelta == 0 && guestDeltas.All(delta => delta == 0))
            return luck.Snapshot();

        return luck.ApplyGuestModifiers(
            dealerDelta,
            guestDeltas,
            "Між раундами удача частково повернулася до рівноваги.");
    }

    public static LuckSnapshot ApplyShiftTransition(LuckState luck, ShiftBalanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        return luck.ApplyGuestModifiers(
            Carry(luck.DealerLuck, settings) - luck.DealerLuck,
            luck.GuestLuck.Select(guest => Carry(guest, settings) - guest).ToArray(),
            "Нова зміна вирівняла стартову удачу за столом.");
    }

    private static int Carry(int luck, ShiftBalanceSettings settings) =>
        settings.EquilibriumLuck + (luck - settings.EquilibriumLuck) * settings.ShiftLuckCarryoverPercent / 100;

    private static int MoveToward(int current, int target, int step)
    {
        if (current > target)
            return -Math.Min(step, current - target);
        if (current < target)
            return Math.Min(step, target - current);
        return 0;
    }
}
