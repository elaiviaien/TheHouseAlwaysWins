using House.Core;

namespace House.Clients;

public sealed record StreakBonusResult(int Streak, decimal Multiplier, decimal BonusTips);

public static class LuckStreakBonus
{
    public static StreakBonusResult Calculate(LuckSnapshot luck, decimal baseTipPerStreak)
    {
        ArgumentNullException.ThrowIfNull(luck);
        if (baseTipPerStreak < 0)
            throw new ArgumentOutOfRangeException(nameof(baseTipPerStreak));

        decimal bonus = luck.Streak > 0
            ? Math.Round(luck.Streak * baseTipPerStreak * luck.Multiplier, 2, MidpointRounding.AwayFromZero)
            : 0m;
        return new StreakBonusResult(luck.Streak, luck.Multiplier, bonus);
    }
}
