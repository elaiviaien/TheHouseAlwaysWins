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
        int clientDelta = MoveToward(luck.ClientLuck, settings.EquilibriumLuck, settings.RoundClientRecovery);
        if (dealerDelta == 0 && clientDelta == 0)
            return luck.Snapshot();

        return luck.ApplyModifier(
            dealerDelta,
            clientDelta,
            "Між раундами удача частково повернулася до рівноваги.");
    }

    public static LuckSnapshot ApplyShiftTransition(LuckState luck, ShiftBalanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        int targetDealer = settings.EquilibriumLuck
            + (luck.DealerLuck - settings.EquilibriumLuck) * settings.ShiftLuckCarryoverPercent / 100;
        int targetClient = settings.EquilibriumLuck
            + (luck.ClientLuck - settings.EquilibriumLuck) * settings.ShiftLuckCarryoverPercent / 100;

        return luck.ApplyModifier(
            targetDealer - luck.DealerLuck,
            targetClient - luck.ClientLuck,
            "Нова зміна вирівняла стартову удачу за столом.");
    }

    private static int MoveToward(int current, int target, int step)
    {
        if (current > target)
            return -Math.Min(step, current - target);
        if (current < target)
            return Math.Min(step, target - current);
        return 0;
    }
}
