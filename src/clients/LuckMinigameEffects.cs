using House.Core;

namespace House.Clients;

public enum LuckTarget { Dealer, Guests }

public sealed record LuckGamesSettings(
    int SlotJackpotDelta,
    int SlotPairDelta,
    int SlotMissPenalty,
    int CoinFlipWinDelta,
    int CoinFlipLossPenalty);

public sealed record SlotSpinOutcome(int Reel1, int Reel2, int Reel3, LuckSnapshot Luck);
public sealed record CoinFlipOutcome(bool Heads, bool GuessedHeads, bool Won, LuckSnapshot Luck);

public static class LuckMinigameEffects
{
    public static SlotSpinOutcome SpinSlotMachine(
        LuckState luck,
        LuckTarget target,
        LuckGamesSettings settings,
        IRandom random)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);

        int r1 = random.NextInt(5);
        int r2 = random.NextInt(5);
        int r3 = random.NextInt(5);

        int delta;
        string reason;
        if (r1 == r2 && r2 == r3)
        {
            delta = settings.SlotJackpotDelta;
            reason = "Казино-автомат: три однакові символи.";
        }
        else if (r1 == r2 || r2 == r3 || r1 == r3)
        {
            delta = settings.SlotPairDelta;
            reason = "Казино-автомат: збіг пари символів.";
        }
        else
        {
            delta = -settings.SlotMissPenalty;
            reason = "Казино-автомат: без збігу символів.";
        }

        LuckSnapshot snapshot = target == LuckTarget.Dealer
            ? luck.ApplyModifier(delta, 0, reason)
            : luck.ApplyModifier(0, -delta, reason);
        return new SlotSpinOutcome(r1, r2, r3, snapshot);
    }

    public static CoinFlipOutcome FlipCoin(
        LuckState luck,
        LuckTarget target,
        bool guessHeads,
        LuckGamesSettings settings,
        IRandom random)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);

        bool heads = random.NextInt(2) == 0;
        bool won = heads == guessHeads;
        int delta = won ? settings.CoinFlipWinDelta : -settings.CoinFlipLossPenalty;
        string reason = won ? "Підкидання монетки: вгадано сторону." : "Підкидання монетки: промах.";

        LuckSnapshot snapshot = target == LuckTarget.Dealer
            ? luck.ApplyModifier(delta, 0, reason)
            : luck.ApplyModifier(0, -delta, reason);
        return new CoinFlipOutcome(heads, guessHeads, won, snapshot);
    }
}
