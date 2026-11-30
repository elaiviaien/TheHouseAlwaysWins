using System.Text.Json;
using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public void StartNewCampaign(int shiftIndex = 0, decimal startingWallet = 0m, int? seed = null)
    {
        EnsureConfigsLoaded();
        if (seed is int s)
            Seed = s;
        _ledger = new DealerLedger(startingWallet);
        BeginShift(shiftIndex, 0m, 0, null, null, 0, 0);
        StartTrickPool();
        Render();
    }

    public void RestoreCheckpoint(ShiftCheckpoint checkpoint)
    {
        EnsureConfigsLoaded();
        Seed = checkpoint.Seed;
        _ledger = new DealerLedger(checkpoint.DealerBalance);
        BeginShift(checkpoint.ShiftIndex, checkpoint.CasinoProfit, checkpoint.CompletedRounds,
            checkpoint.DealerLuck, checkpoint.ClientLuck, checkpoint.BossAnger, checkpoint.CrowdSuspicion,
            applyStartRelief: checkpoint.StartsNewShift ?? checkpoint.CompletedRounds == 0,
            cleanRoundStreak: checkpoint.CleanRoundStreak, trickStreak: checkpoint.TrickStreak);
        if (checkpoint.GuestLuck is { } values && values.Length == _luck!.GuestCount)
        {
            var deltas = values.Select((value, seat) => value - _luck.LuckOfGuest(seat)).ToArray();
            _luck.ApplyGuestModifiers(0, deltas, "Відновлено удачу гостей зі збереження.");
        }
        _luckGameUsedThisRound = checkpoint.LuckGameUsed ?? !(checkpoint.StartsNewShift ?? false);
        StartTrickPool();
        Render();
    }

    private void EnsureConfigsLoaded()
    {
        if (_progression is not null)
            return;
        _progression = Read<ShiftProgressionConfig>("core/config/shifts.json");
        _roster = Read<ShiftGuestRoster>("clients/config/shift-guests.json");
        _economy = Read<EconomySettings>("core/config/economy.json");
        _luckGames = Read<LuckGamesSettings>("clients/config/luck-games.json");
        LoadRoundLuckRules();
        _riskBalance = Read<ShiftRiskBalance>("risk/config/shift-balance.json");
        _alerts = Read<RiskAlertThresholds>("risk/config/alerts.json");
        _wheelRules = Read<WheelInputRules>("table/config/wheel-manipulation.json");
        _wheelPlanner = new RouletteInfluencePlanner(Read<RouletteInfluenceRules>("core/config/roulette-influence.json"));
        _diceRules = Read<DiceInfluenceRules>("core/config/dice-influence.json");
        _dicePlanner = new DiceBouncePlanner(_diceRules);
        _diceInputRules = Read<DiceInputRules>("table/config/dice-throw.json");
    }

    private void BeginShift(int shiftIndex, decimal startingProfit, int completedRounds,
        int? dealerLuck, int? guestLuck, int bossAnger, int crowdSuspicion, bool applyStartRelief = true,
        int cleanRoundStreak = 0, int trickStreak = 0)
    {
        _shiftIndex = Math.Clamp(shiftIndex, 0, _progression!.Shifts.Length - 1);
        ShiftSettings settings = _progression.ForShift(_shiftIndex);
        ShiftGuests shiftGuests = _roster!.ForShift(_shiftIndex);

        _shiftName = IsTraining ? "Навчання" : shiftGuests.Name;
        _roundLimit = PracticeTableMode is not null ? 3 : settings.RoundLimit;
        _profitTarget = settings.ProfitTarget;
        _completedRounds = Math.Clamp(completedRounds, 0, _roundLimit);
        _shiftProfit = startingProfit;
        _shiftFinished = _completedRounds >= _roundLimit;
        _shiftStarted = true;
        _roundActive = false;
        _roundSettled = false;
        _exposedThisRound = false;
        _luckGameUsedThisRound = false;

        _playlist = PracticeTableMode is CasinoGameType pinned
            ? Enumerable.Repeat(pinned, _roundLimit).ToArray()
            : IsTraining ? CreateTrainingPlaylist(_roundLimit)
            : ShiftGamePlaylist.Generate(_roundLimit, new SeededRandom((Seed + _shiftIndex * 37) ^ 0x5A));

        _exerciseOrder = TableExercise.Shuffle(Seed);
        _guestSettings = shiftGuests.Guests.Select(g => g.ToSettings()).ToArray();
        _guests = _guestSettings.Select(s => new RegularClient(s)).ToArray();
        _guestNames = shiftGuests.Guests.Select(g => g.Name).ToArray();
        _tableBetSettings = shiftGuests.TableBets;

        _luck = new LuckState(TableLuckConfig(), guestCount: _guests.Length, trickStreak: trickStreak);
        if (dealerLuck is int dl && guestLuck is int gl)
            _luck.ApplyModifier(dl - _luck.DealerLuck, gl - _luck.ClientLuck, "Відновлено удачу зі збереження.");
        _lastLuckChange = _luck.Snapshot().LastReason;
        _roundLuckNote = "";

        RiskSettings riskSettings = Read<RiskSettings>("risk/config/first-shift.json");
        _risk = _riskBalance!.StartShift(riskSettings, _shiftIndex, Math.Min(bossAnger, riskSettings.Maximum),
            Math.Min(crowdSuspicion, riskSettings.Maximum), applyStartRelief);
        _recovery = new RiskRecoveryTracker(_riskBalance.Recovery, cleanRoundStreak);
        _report = null;
        _peekedBottom = null;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _knownTopCard = null;
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        ClearCards();
    }

    private static CasinoGameType[] CreateTrainingPlaylist(int rounds)
    {
        CasinoGameType[] tables = { CasinoGameType.Blackjack, CasinoGameType.Roulette, CasinoGameType.Dice };
        return Enumerable.Range(0, rounds).Select(index => tables[index % tables.Length]).ToArray();
    }

    private void SaveCheckpoint()
    {
        if (IsTraining || PracticeTableMode is not null)
            return;

        bool advanceShift = _shiftFinished && HasNextShift;
        CheckpointSaved?.Invoke(new ShiftCheckpoint(
            ShiftIndex: advanceShift ? _shiftIndex + 1 : _shiftIndex,
            Seed: Seed,
            CompletedRounds: advanceShift ? 0 : _completedRounds,
            CasinoProfit: advanceShift ? 0m : _shiftProfit,
            DealerBalance: _ledger.Balance,
            DealerLuck: _luck!.DealerLuck,
            ClientLuck: _luck.ClientLuck,
            BossAnger: _risk!.Boss,
            CrowdSuspicion: _risk.Crowd,
            StartsNewShift: advanceShift,
            GuestLuck: advanceShift ? null : _luck.GuestLuck.ToArray(),
            LuckGameUsed: !advanceShift && _luckGameUsedThisRound,
            CleanRoundStreak: advanceShift ? 0 : _recovery!.CleanRoundStreak,
            TrickStreak: advanceShift ? 0 : _luck.Streak));
    }

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"), JsonOpts)
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
