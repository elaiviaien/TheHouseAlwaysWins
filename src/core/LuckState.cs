namespace House.Core;

public enum CasinoGameType
{
    Blackjack = 0,
    Roulette = 1,
    Dice = 2
}

public sealed record LuckConfig(
    int DefaultDealerLuck,
    int DefaultClientLuck,
    int MinimumLuck,
    int MaximumLuck,
    int ToolDealerLuckBonus,
    int ToolClientLuckDrain,
    int MinigameDealerLuckGain,
    int MinigameClientLuckDrain,
    int MinigameFailureDealerPenalty,
    int ClientCheatLuckSurge,
    int StreakBonusPerStep,
    int MaximumStreakMultiplier, decimal[]? StreakMultipliers = null)
{
    public void Validate()
    {
        if (MinimumLuck < 0 || MaximumLuck <= MinimumLuck
            || DefaultDealerLuck < MinimumLuck || DefaultDealerLuck > MaximumLuck
            || DefaultClientLuck < MinimumLuck || DefaultClientLuck > MaximumLuck
            || ToolDealerLuckBonus < 0 || ToolClientLuckDrain < 0
            || MinigameDealerLuckGain <= 0 || MinigameClientLuckDrain < 0
            || MinigameFailureDealerPenalty < 0 || ClientCheatLuckSurge <= 0
            || StreakBonusPerStep < 0 || MaximumStreakMultiplier < 1
            || (StreakMultipliers is not null && (StreakMultipliers.Length == 0 || StreakMultipliers.Any(value => value < 1 || value > MaximumStreakMultiplier))))
        {
            throw new ArgumentException("Invalid luck configuration.");
        }
    }
}

public sealed record LuckSnapshot(
    int DealerLuck,
    int ClientLuck,
    int NetAdvantage,
    int Streak,
    decimal Multiplier,
    string LastReason,
    IReadOnlyList<int> GuestLuck);

public sealed class LuckState
{
    private readonly LuckConfig _config;
    private int _dealerLuck;
    private int[] _guestLuck;
    private int _streak;
    private string _lastReason = "";

    public LuckState(LuckConfig config, int equippedToolsCount = 0, int guestCount = 1, int trickStreak = 0)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        if (equippedToolsCount < 0) throw new ArgumentOutOfRangeException(nameof(equippedToolsCount));
        if (guestCount < 1) throw new ArgumentOutOfRangeException(nameof(guestCount));
        ArgumentOutOfRangeException.ThrowIfNegative(trickStreak);
        _streak = trickStreak;
        _config = config;
        _dealerLuck = Clamp(config.DefaultDealerLuck + equippedToolsCount * config.ToolDealerLuckBonus);
        int guestStart = Clamp(config.DefaultClientLuck - equippedToolsCount * config.ToolClientLuckDrain);
        _guestLuck = Enumerable.Repeat(guestStart, guestCount).ToArray();
    }

    public int DealerLuck => _dealerLuck;
    public int GuestCount => _guestLuck.Length;
    public IReadOnlyList<int> GuestLuck => Array.AsReadOnly(_guestLuck.ToArray());
    /// <summary>Середня удача гостей за столом; її зберігає checkpoint і з нею порівнюють удачу круп'є.</summary>
    public int ClientLuck => (int)Math.Round(_guestLuck.Average(), MidpointRounding.AwayFromZero);
    public int NetAdvantage => _dealerLuck - ClientLuck;

    public int LuckOfGuest(int seat) => _guestLuck[CheckSeat(seat)];
    public int Streak => _streak;
    public decimal Multiplier => MultiplierFor(_streak);
    private decimal MultiplierFor(int streak) => _config.StreakMultipliers is { Length: > 0 } values
        ? values[Math.Min(streak, values.Length - 1)] : Math.Min(_config.MaximumStreakMultiplier, 1 + streak / 2);

    public LuckSnapshot Snapshot() => new(_dealerLuck, ClientLuck, NetAdvantage, _streak, Multiplier, _lastReason, GuestLuck);
    public LuckSnapshot PreviewPhysicalOperation(bool quietSuccess, int maximumStreak)
    {
        if (maximumStreak < 1) throw new ArgumentOutOfRangeException(nameof(maximumStreak));
        int next = quietSuccess ? _streak >= maximumStreak ? maximumStreak : _streak + 1 : 0;
        decimal multiplier = MultiplierFor(next);
        return new(_dealerLuck, ClientLuck, NetAdvantage, next, multiplier,
            quietSuccess ? $"Тиха операція: серія майстерності x{multiplier}." : "Помітна або неточна операція перервала серію майстерності.",
            GuestLuck);
    }
    public LuckSnapshot RecordPhysicalOperation(bool quietSuccess, int maximumStreak)
    {
        LuckSnapshot next = PreviewPhysicalOperation(quietSuccess, maximumStreak);
        _streak = next.Streak; _lastReason = next.LastReason; return next;
    }

    public LuckSnapshot RecordDealerMinigame(bool success, int rewardMultiplier = 1)
    {
        if (rewardMultiplier < 1) throw new ArgumentOutOfRangeException(nameof(rewardMultiplier));
        if (success)
        {
            _streak++;
            int gain = (_config.MinigameDealerLuckGain + (_streak - 1) * _config.StreakBonusPerStep) * rewardMultiplier;
            int drain = (int)decimal.Ceiling(_config.MinigameClientLuckDrain * Multiplier);
            _dealerLuck = Clamp(_dealerLuck + gain);
            ShiftAllGuests(-drain);
            _lastReason = $"Трюк вдався (серія x{Multiplier}): удача круп'є +{gain}, удача столу −{drain}.";
        }
        else
        {
            _streak = 0;
            _dealerLuck = Clamp(_dealerLuck - _config.MinigameFailureDealerPenalty);
            _lastReason = $"Зрив трюку: серію втрачено, удача круп'є −{_config.MinigameFailureDealerPenalty}.";
        }
        return Snapshot();
    }

    public LuckSnapshot RecordClientCheat(bool intercepted)
    {
        if (intercepted)
        {
            _streak++;
            int drain = _config.MinigameClientLuckDrain + _config.MinigameDealerLuckGain;
            ShiftAllGuests(-drain);
            _dealerLuck = Clamp(_dealerLuck + _config.MinigameDealerLuckGain);
            _lastReason = $"Махінацію клієнта перехоплено: удача клієнта −{drain}, удача круп'є +{_config.MinigameDealerLuckGain}.";
        }
        else
        {
            _streak = 0;
            _dealerLuck = Clamp(_dealerLuck - _config.MinigameFailureDealerPenalty);
            ShiftAllGuests(_config.ClientCheatLuckSurge);
            _lastReason = $"Клієнт схитрував непоміченим: його удача злетіла на +{_config.ClientCheatLuckSurge}!";
        }
        return Snapshot();
    }

    public LuckSnapshot ApplyModifier(int dealerDelta, int clientDelta, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Luck change requires a visible reason.", nameof(reason));
        _dealerLuck = Clamp(_dealerLuck + dealerDelta);
        ShiftAllGuests(clientDelta);
        _lastReason = reason;
        return Snapshot();
    }

    public LuckSnapshot ApplyGuestModifier(int seat, int guestDelta, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Luck change requires a visible reason.", nameof(reason));
        int index = CheckSeat(seat);
        _guestLuck[index] = Clamp(_guestLuck[index] + guestDelta);
        _lastReason = reason;
        return Snapshot();
    }

    public LuckSnapshot ApplyGuestModifiers(int dealerDelta, IReadOnlyList<int> guestDeltas, string reason)
    {
        ArgumentNullException.ThrowIfNull(guestDeltas);
        if (guestDeltas.Count != _guestLuck.Length) throw new ArgumentException("Each seated guest needs a luck delta.", nameof(guestDeltas));
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Luck change requires a visible reason.", nameof(reason));
        _dealerLuck = Clamp(_dealerLuck + dealerDelta);
        for (int seat = 0; seat < _guestLuck.Length; seat++)
            _guestLuck[seat] = Clamp(_guestLuck[seat] + guestDeltas[seat]);
        _lastReason = reason;
        return Snapshot();
    }

    /// <summary>Гості на перших місцях лишаються зі своєю удачею, нові сідають із середньою удачею столу.</summary>
    public LuckSnapshot SeatGuests(int guestCount, string reason)
    {
        if (guestCount < 1) throw new ArgumentOutOfRangeException(nameof(guestCount));
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Luck change requires a visible reason.", nameof(reason));
        int average = ClientLuck;
        _guestLuck = Enumerable.Range(0, guestCount)
            .Select(seat => seat < _guestLuck.Length ? _guestLuck[seat] : average)
            .ToArray();
        _lastReason = reason;
        return Snapshot();
    }

    public bool ShouldTriggerLuckBias(IRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        int magnitude = Math.Min(75, Math.Abs(NetAdvantage));
        if (magnitude == 0) return false;
        int roll = random.NextInt(100);
        if (roll < 0 || roll >= 100) throw new ArgumentOutOfRangeException(nameof(random));
        return roll < magnitude;
    }

    private void ShiftAllGuests(int delta)
    {
        for (int seat = 0; seat < _guestLuck.Length; seat++)
            _guestLuck[seat] = Clamp(_guestLuck[seat] + delta);
    }

    private int CheckSeat(int seat) => seat >= 0 && seat < _guestLuck.Length
        ? seat
        : throw new ArgumentOutOfRangeException(nameof(seat));

    private int Clamp(int value) => Math.Clamp(value, _config.MinimumLuck, _config.MaximumLuck);
}
