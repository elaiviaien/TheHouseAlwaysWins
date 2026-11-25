using House.Core;

namespace House.Clients;

public enum LuckTarget { Dealer, Guests }

public sealed record LuckGamesSettings(
    int SlotSymbolCount,
    int SlotJackpotDelta,
    int SlotPairDelta,
    int SlotMissPenalty,
    int CoinFlipWinDelta,
    int CoinFlipLossPenalty)
{
    public void Validate()
    {
        if (SlotSymbolCount < 2 || SlotPairDelta < 0 || SlotJackpotDelta < SlotPairDelta
            || SlotMissPenalty < 0 || CoinFlipWinDelta < 0 || CoinFlipLossPenalty < 0)
            throw new ArgumentException("Invalid luck game settings.");
    }
}

public sealed record SlotSpinOutcome(int Reel1, int Reel2, int Reel3, LuckSnapshot Luck);
public sealed record CoinFlipOutcome(bool Heads, bool GuessedHeads, bool Won, LuckSnapshot Luck);

public static class LuckMinigameEffects
{
    public static SlotSpinOutcome SpinSlotMachine(
        LuckState luck,
        LuckTarget target,
        LuckGamesSettings settings,
        IRandom random,
        int? guestSeat = null)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        settings.Validate();
        CheckTarget(luck, target, guestSeat);

        int r1 = CheckedRandom.Next(random, settings.SlotSymbolCount);
        int r2 = CheckedRandom.Next(random, settings.SlotSymbolCount);
        int r3 = CheckedRandom.Next(random, settings.SlotSymbolCount);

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

        LuckSnapshot snapshot = Apply(luck, target, guestSeat, delta, reason);
        return new SlotSpinOutcome(r1, r2, r3, snapshot);
    }

    public static CoinFlipOutcome FlipCoin(
        LuckState luck,
        LuckTarget target,
        bool guessHeads,
        LuckGamesSettings settings,
        IRandom random,
        int? guestSeat = null)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        settings.Validate();
        CheckTarget(luck, target, guestSeat);

        bool heads = CheckedRandom.Next(random, 2) == 0;
        bool won = heads == guessHeads;
        int delta = won ? settings.CoinFlipWinDelta : -settings.CoinFlipLossPenalty;
        string reason = won ? "Підкидання монетки: вгадано сторону." : "Підкидання монетки: промах.";

        LuckSnapshot snapshot = Apply(luck, target, guestSeat, delta, reason);
        return new CoinFlipOutcome(heads, guessHeads, won, snapshot);
    }

    private static void CheckTarget(LuckState luck, LuckTarget target, int? guestSeat)
    {
        if (guestSeat is null)
            return;
        if (target != LuckTarget.Guests)
            throw new ArgumentException("Only guest luck can target a seat.", nameof(guestSeat));
        luck.LuckOfGuest(guestSeat.Value);
    }

    // Виграш гравця в автоматі чи монетці знижує удачу гостей: обраного гостя або всіх за столом.
    private static LuckSnapshot Apply(LuckState luck, LuckTarget target, int? guestSeat, int delta, string reason) =>
        target == LuckTarget.Dealer ? luck.ApplyModifier(delta, 0, reason)
        : guestSeat is int seat ? luck.ApplyGuestModifier(seat, -delta, $"{reason} Гість {seat + 1}.")
        : luck.ApplyModifier(0, -delta, reason);
}
