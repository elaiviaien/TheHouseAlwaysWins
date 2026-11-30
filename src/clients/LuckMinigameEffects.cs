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
        CheckInputs(luck, target, settings, random, guestSeat);

        int left = CheckedRandom.Next(random, settings.SlotSymbolCount);
        int middle = CheckedRandom.Next(random, settings.SlotSymbolCount);
        int right = CheckedRandom.Next(random, settings.SlotSymbolCount);

        int delta;
        string reason;
        if (left == middle && middle == right)
        {
            delta = settings.SlotJackpotDelta;
            reason = "Казино-автомат: три однакові символи.";
        }
        else if (left == middle || middle == right || left == right)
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
        return new SlotSpinOutcome(left, middle, right, snapshot);
    }

    public static CoinFlipOutcome FlipCoin(
        LuckState luck,
        LuckTarget target,
        bool guessHeads,
        LuckGamesSettings settings,
        IRandom random,
        int? guestSeat = null)
    {
        CheckInputs(luck, target, settings, random, guestSeat);

        bool heads = CheckedRandom.Next(random, 2) == 0;
        bool won = heads == guessHeads;
        int delta = won ? settings.CoinFlipWinDelta : -settings.CoinFlipLossPenalty;
        string reason = won ? "Підкидання монетки: вгадано сторону." : "Підкидання монетки: промах.";

        LuckSnapshot snapshot = Apply(luck, target, guestSeat, delta, reason);
        return new CoinFlipOutcome(heads, guessHeads, won, snapshot);
    }

    private static void CheckInputs(
        LuckState luck, LuckTarget target, LuckGamesSettings settings, IRandom random, int? guestSeat)
    {
        ArgumentNullException.ThrowIfNull(luck);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        settings.Validate();

        if (target is not (LuckTarget.Dealer or LuckTarget.Guests))
            throw new ArgumentOutOfRangeException(nameof(target));
        if (guestSeat is int seat)
        {
            if (target != LuckTarget.Guests)
                throw new ArgumentException("Only guest luck can target a seat.", nameof(guestSeat));
            luck.LuckOfGuest(seat);
        }
    }

    // Виграш гравця в автоматі чи монетці знижує удачу гостей: обраного гостя або всіх за столом.
    private static LuckSnapshot Apply(LuckState luck, LuckTarget target, int? guestSeat, int delta, string reason)
    {
        if (target == LuckTarget.Dealer)
            return luck.ApplyModifier(delta, 0, reason);

        if (guestSeat is int seat)
            return luck.ApplyGuestModifier(seat, -delta, $"{reason} Гість {seat + 1}.");

        return luck.ApplyModifier(0, -delta, reason);
    }
}
