using System.Text.Json;
using Godot;
using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable : PanelContainer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    [Export] public int Seed { get; set; } = 19;

    public event Action? ExitToMenuRequested;
    public event Action<ShiftCheckpoint>? CheckpointSaved;
    public event Action<string>? SfxRequested;

    public bool ExtendedTiming { get; set; }
    public CasinoGameType? PracticeTableMode { get; set; }

    private Label _heading = null!;
    private Label _progress = null!;
    private Label _cards = null!;
    private Label _result = null!;
    private HBoxContainer _trickBar = null!;
    private Button _advance = null!;
    private Button _peek = null!;
    private Button _swap = null!;
    private Button _pause = null!;

    // Dynamic secondary controls in TrickBar
    private Button _reorderBtn = null!;
    private Button _magnetBtn = null!;
    private Button _sectorBtn = null!;
    private Button _diceHoldBtn = null!;
    private Button _rimBtn = null!;
    private Button _slotBtn = null!;
    private Button _coinBtn = null!;
    private Button _menuBtn = null!;

    // Shift progression & config
    private ShiftProgressionConfig? _progression;
    private ShiftGuestRoster? _roster;
    private int _shiftIndex;
    private string _shiftName = "";
    private int _roundLimit;
    private int _completedRounds;
    private decimal _profitTarget;
    private decimal _shiftProfit;
    private bool _shiftFinished;
    private bool _shiftStarted;
    private CasinoGameType[] _playlist = Array.Empty<CasinoGameType>();

    // Core / Risk / Clients / Logic
    private TimingConfig? _timing;
    private EconomySettings? _economy;
    private DealerLedger _ledger = new();
    private MoneyReport? _report;
    private LuckState? _luck;
    private LuckGamesSettings? _luckGames;
    private RiskService? _risk;
    private ShiftRiskBalance? _riskBalance;
    private RiskRecoveryTracker? _recovery;
    private RiskAlertThresholds? _alerts;
    private RegularClient[] _guests = Array.Empty<RegularClient>();
    private GuestSettings[] _guestSettings = Array.Empty<GuestSettings>();
    private string[] _guestNames = Array.Empty<string>();
    private TableBetSettings? _tableBetSettings;
    private IRandom _rng = new SeededRandom(19);
    private IRandom _bets = new SeededRandom(~19);

    // Active round state (Blackjack / Roulette / Dice)
    private CasinoGameType _activeGame = CasinoGameType.Blackjack;
    private BlackjackRound? _bjRound;
    private RouletteGame? _roulette;
    private RouletteInfluencePlanner? _wheelPlanner;
    private WheelInputRules? _wheelRules;
    private WheelManipulation? _wheelManip;
    private bool _magnetHeld;
    private int _selectedPocketIndex;
    private List<(int Seat, RouletteBet Bet)> _rouletteSeatBets = new();
    private RouletteResult? _lastRouletteResult;

    private DiceInfluenceRules? _diceRules;
    private DiceBouncePlanner? _dicePlanner;
    private DiceInputRules? _diceInputRules;
    private DiceThrowControl? _diceThrow;
    private bool _diceHeld;
    private int _selectedRim;
    private DieOrientation _dieOrientation = DieOrientation.Standard;
    private List<(int Seat, GuestDiceBet Bet)> _diceSeatBets = new();
    private bool _roundActive;
    private bool _roundSettled;

    // Feedback & UI state
    private IReadOnlyList<Settlement>? _lastBjPayouts;
    private decimal _lastRoundProfit;
    private Card? _peekedBottom;
    private double _swapCursor;
    private int _swapRepetitions;
    private bool _exposedThisRound;
    private bool _luckGameUsedThisRound;
    private string _cause = "";
    private string _roundLog = "";
    private bool _paused;

    public bool IsShiftStarted => _shiftStarted;
    public int CurrentShiftIndex => _shiftIndex;
    public int CompletedRounds => _completedRounds;
    public bool IsShiftFinished => _shiftFinished;
    public CasinoGameType ActiveGame => _activeGame;

    public override void _Ready()
    {
        _heading = GetNode<Label>("Content/Heading");
        _progress = GetNode<Label>("Content/Progress");
        _cards = GetNode<Label>("Content/Cards");
        _result = GetNode<Label>("Content/Result");
        _trickBar = GetNode<HBoxContainer>("Content/TrickBar");
        _advance = GetNode<Button>("Content/Actions/Advance");
        _peek = GetNode<Button>("Content/Actions/Peek");
        _swap = GetNode<Button>("Content/Actions/Swap");
        _pause = GetNode<Button>("Content/Actions/Pause");

        _reorderBtn = AddTrickButton("Перекласти нагору", MoveBottomToTop);
        _sectorBtn = AddTrickButton("Сектор: 0", CycleRouletteSector);
        _magnetBtn = AddTrickButton("Магніт (тримати)", null);
        _magnetBtn.ButtonDown += () => { if (!_paused) _magnetHeld = true; };
        _magnetBtn.ButtonUp += () => { _magnetHeld = false; Render(); };

        _rimBtn = AddTrickButton("Бортик 1 · Грань 1", CycleDiceRim);
        _diceHoldBtn = AddTrickButton("Кидок (тримати)", null);
        _diceHoldBtn.ButtonDown += () => { if (!_paused) _diceHeld = true; };
        _diceHoldBtn.ButtonUp += () => { _diceHeld = false; Render(); };

        _slotBtn = AddTrickButton("Автомат (удача)", PlaySlotLuck);
        _coinBtn = AddTrickButton("Монетка (удача)", PlayCoinLuck);
        _menuBtn = AddTrickButton("До меню", () => ExitToMenuRequested?.Invoke());

        _advance.Pressed += Advance;
        _peek.Pressed += PeekBottom;
        _swap.Pressed += AttemptSwap;
        _pause.Pressed += TogglePause;

        EnsureConfigsLoaded();
        Render();
        _advance.GrabFocus();
    }

    private Button AddTrickButton(string text, Action? callback)
    {
        var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 36) };
        if (callback is not null)
            btn.Pressed += callback;
        _trickBar.AddChild(btn);
        return btn;
    }

    public void StartNewCampaign(int shiftIndex = 0, decimal startingWallet = 0m, int? seed = null)
    {
        EnsureConfigsLoaded();
        if (seed is int s)
            Seed = s;
        _ledger = new DealerLedger(startingWallet);
        BeginShift(shiftIndex, startingProfit: 0m, completedRounds: 0, dealerLuck: null, guestLuck: null, bossAnger: 0, crowdSuspicion: 0);
        Render();
    }

    public void RestoreCheckpoint(ShiftCheckpoint checkpoint)
    {
        EnsureConfigsLoaded();
        Seed = checkpoint.Seed;
        _ledger = new DealerLedger(checkpoint.DealerBalance);
        BeginShift(
            checkpoint.ShiftIndex,
            checkpoint.CasinoProfit,
            checkpoint.CompletedRounds,
            checkpoint.DealerLuck,
            checkpoint.ClientLuck,
            checkpoint.BossAnger,
            checkpoint.CrowdSuspicion);
        Render();
    }

    public override void _Process(double delta)
    {
        if (_paused || !_shiftStarted || _shiftFinished)
            return;

        if (_timing is not null)
            _swapCursor = (_swapCursor + delta / _timing.SwapDuration) % 1.0;

        if (_activeGame == CasinoGameType.Roulette && _wheelManip is { Result: null })
        {
            _wheelManip.Tick(delta, _magnetHeld, _paused);
            if (_magnetHeld)
                Render();
        }

        if (_activeGame == CasinoGameType.Dice && _diceThrow is { Result: null })
        {
            _diceThrow.Tick(delta, _diceHeld, _paused);
            if (_diceHeld)
                Render();
        }
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && _shiftStarted)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
        else if (input is InputEventKey { Keycode: Key.Space, Pressed: true, Echo: false } && !_paused)
        {
            Advance();
            GetViewport().SetInputAsHandled();
        }
    }

    public void TogglePause()
    {
        if (!_shiftStarted || _shiftFinished)
            return;
        _paused = !_paused;
        _magnetHeld = false;
        _diceHeld = false;
        Render();
        (_paused ? _pause : _advance).GrabFocus();
    }

    public void Advance()
    {
        if (_paused)
            return;

        EnsureConfigsLoaded();

        if (!_shiftStarted)
        {
            StartNewCampaign(0);
            return;
        }

        if (_shiftFinished)
        {
            if (PracticeTableMode is not null || _shiftIndex + 1 >= _progression!.Shifts.Length)
            {
                ExitToMenuRequested?.Invoke();
                return;
            }
            BeginShift(_shiftIndex + 1, 0m, 0, _luck?.DealerLuck, _luck?.ClientLuck, _risk?.Boss ?? 0, _risk?.Crowd ?? 0);
            Render();
            return;
        }

        if (!_roundActive || _roundSettled)
        {
            StartNextRound();
            Render();
            return;
        }

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                StepBlackjack();
                break;
            case CasinoGameType.Roulette:
                SettleRoulette();
                break;
            case CasinoGameType.Dice:
                SettleDice();
                break;
        }

        Render();
    }

    private void EnsureConfigsLoaded()
    {
        if (_progression is not null)
            return;
        _progression = Read<ShiftProgressionConfig>("core/config/shifts.json");
        _roster = Read<ShiftGuestRoster>("clients/config/shift-guests.json");
        _timing = Read<TimingConfig>("table/config/timing.json");
        _economy = Read<EconomySettings>("core/config/economy.json");
        _luckGames = Read<LuckGamesSettings>("clients/config/luck-games.json");
        _riskBalance = Read<ShiftRiskBalance>("risk/config/shift-balance.json");
        _alerts = Read<RiskAlertThresholds>("risk/config/alerts.json");
        _wheelRules = Read<WheelInputRules>("table/config/wheel-manipulation.json");
        _wheelPlanner = new RouletteInfluencePlanner(Read<RouletteInfluenceRules>("core/config/roulette-influence.json"));
        _diceRules = Read<DiceInfluenceRules>("core/config/dice-influence.json");
        _dicePlanner = new DiceBouncePlanner(_diceRules);
        _diceInputRules = Read<DiceInputRules>("table/config/dice-throw.json");
    }

    private void BeginShift(
        int shiftIndex,
        decimal startingProfit,
        int completedRounds,
        int? dealerLuck,
        int? guestLuck,
        int bossAnger,
        int crowdSuspicion)
    {
        _shiftIndex = Math.Clamp(shiftIndex, 0, _progression!.Shifts.Length - 1);
        ShiftSettings settings = _progression.ForShift(_shiftIndex);
        ShiftGuests shiftGuests = _roster!.ForShift(_shiftIndex);

        _shiftName = shiftGuests.Name;
        _roundLimit = PracticeTableMode is not null ? 3 : settings.RoundLimit;
        _profitTarget = settings.ProfitTarget;
        _completedRounds = Math.Clamp(completedRounds, 0, _roundLimit);
        _shiftProfit = startingProfit;
        _shiftFinished = _completedRounds >= _roundLimit;
        _shiftStarted = true;
        _roundActive = false;
        _roundSettled = false;

        _rng = new SeededRandom(Seed + _shiftIndex * 101);
        _bets = new SeededRandom(~(Seed + _shiftIndex * 101));

        _playlist = PracticeTableMode is CasinoGameType pinned
            ? Enumerable.Repeat(pinned, _roundLimit).ToArray()
            : ShiftGamePlaylist.Generate(_roundLimit, new SeededRandom((Seed + _shiftIndex * 37) ^ 0x5A));

        _guestSettings = shiftGuests.Guests.Select(g => g.ToSettings()).ToArray();
        _guests = _guestSettings.Select(s => new RegularClient(s)).ToArray();
        _guestNames = shiftGuests.Guests.Select(g => g.Name).ToArray();
        _tableBetSettings = shiftGuests.TableBets;

        var luckCfg = Read<LuckConfig>("clients/config/luck.json");
        _luck = new LuckState(luckCfg, guestCount: _guests.Length);
        if (dealerLuck is int dl && guestLuck is int gl)
            _luck.ApplyModifier(dl - _luck.DealerLuck, gl - _luck.ClientLuck, "Відновлено удачу зі збереження.");

        _risk = _riskBalance!.StartShift(Read<RiskSettings>("risk/config/first-shift.json"), shiftIndex: _shiftIndex);
        _recovery = new RiskRecoveryTracker(_riskBalance.Recovery);
        _report = null;
        _peekedBottom = null;
        _swapRepetitions = 0;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
    }

    private void StartNextRound()
    {
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        _roundActive = true;
        _roundSettled = false;
        _exposedThisRound = false;
        _luckGameUsedThisRound = false;
        _peekedBottom = null;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _magnetHeld = false;
        _diceHeld = false;

        SfxRequested?.Invoke("chips");

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                _bjRound = new BlackjackRound(_rng, _guests.Length);
                for (int seat = 0; seat < _guests.Length; seat++)
                    _bjRound.PlaceBet(seat, _guests[seat].ChooseStake(_bets));
                _bjRound.CloseBets();
                break;

            case CasinoGameType.Roulette:
                _roulette = new RouletteGame(_rng, bank: 5000) { Luck = _luck };
                _rouletteSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    RouletteBet bet = GuestTableBets.ChooseRouletteBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _roulette.AddBet(bet.Type, bet.Stake, bet.Number);
                    _rouletteSeatBets.Add((seat, bet));
                }
                _selectedPocketIndex = 0;
                _wheelManip = new WheelManipulation(_wheelRules!, WheelTool.Magnet, _selectedPocketIndex, radius: 2, assisted: ExtendedTiming);
                break;

            case CasinoGameType.Dice:
                _diceSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    GuestDiceBet bet = GuestTableBets.ChooseDiceBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _diceSeatBets.Add((seat, bet));
                }
                _selectedRim = 0;
                _dieOrientation = DieOrientation.Standard;
                _diceThrow = new DiceThrowControl(_diceInputRules!, _selectedRim, assisted: ExtendedTiming);
                break;
        }
    }

    private void StepBlackjack()
    {
        if (_bjRound is null)
            return;

        switch (_bjRound.Phase)
        {
            case RoundPhase.BetsClosed:
                _bjRound.DealInitialCards();
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.ClientTurns:
                var snapshot = _bjRound.Snapshot();
                int seat = snapshot.ActiveSeat!.Value;
                _bjRound.Act(seat, _guests[seat].Decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.DealerTurn:
                _bjRound.StepDealer();
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.Settlements:
                _lastBjPayouts = _bjRound.Settle();
                decimal profit = _lastBjPayouts.Sum(p => p.CasinoProfit);
                CompleteRound(profit, string.Join("\n", _lastBjPayouts.Select(p =>
                    $"{GuestLabel(p.Seat)}: виплата {p.Returned:0.##} (прибуток казино {p.CasinoProfit:+0.##;-0.##;0})")));
                break;
        }
    }

    private void SettleRoulette()
    {
        if (_roulette is null || _wheelManip is null || _wheelPlanner is null)
            return;

        WheelGestureResult gesture = _wheelManip.Finish();
        int centerPocket = RouletteGame.Wheel[_selectedPocketIndex];
        if (gesture.Strength > 0)
        {
            RouletteInfluencePreview preview = _wheelPlanner.Preview(_roulette.Bets, centerPocket, radius: 2, strength: gesture.Strength);
            if (preview.Legal)
            {
                int steered = _wheelPlanner.PickWeightedPocket(preview, _rng);
                _roulette.SteerNextSpin(steered);
                _luck?.RecordDealerMinigame(success: !gesture.Exposed);
            }
        }
        if (gesture.Exposed)
        {
            _exposedThisRound = true;
            AddCause(TrickRiskBridge.ApplyTrickExposure(_risk!, "magnet-overheat", $"mag-{_shiftIndex}-{_completedRounds}"));
            SfxRequested?.Invoke("warning");
        }

        _lastRouletteResult = _roulette.Spin();
        decimal houseProfit = _lastRouletteResult.Staked - _lastRouletteResult.Returned;
        string color = _lastRouletteResult.Number == 0 ? "Зелене" : RouletteGame.IsRed(_lastRouletteResult.Number) ? "Червоне" : "Чорне";
        string details = $"Випало число {_lastRouletteResult.Number} ({color}).\n" +
            string.Join("\n", _rouletteSeatBets.Select(item =>
            {
                int ret = RouletteGame.ReturnFor(item.Bet, _lastRouletteResult.Number);
                return $"{GuestLabel(item.Seat)} ({FormatRouletteBet(item.Bet)}): виплата {ret}";
            }));
        CompleteRound(houseProfit, details);
    }

    private void SettleDice()
    {
        if (_diceThrow is null || _dicePlanner is null)
            return;

        DiceThrowResult gesture = _diceThrow.Release();
        int first, second;
        if (gesture.Thrown && gesture.Quality > 0)
        {
            DiceBouncePreview preview = _dicePlanner.Preview(_dieOrientation, gesture.Quality);
            (first, second) = _dicePlanner.RollPrepared(preview, _rng);
            _luck?.RecordDealerMinigame(success: !gesture.Exposed);
        }
        else
        {
            first = _rng.NextInt(6) + 1;
            second = _rng.NextInt(6) + 1;
        }

        if (gesture.Exposed)
        {
            _exposedThisRound = true;
            AddCause(TrickRiskBridge.ApplyTrickExposure(_risk!, "dice-exposed", $"dice-{_shiftIndex}-{_completedRounds}"));
            SfxRequested?.Invoke("warning");
        }

        int sum = first + second;
        bool isDouble = first == second;
        decimal houseProfit = 0m;
        var lines = new List<string> { $"Кидок: [{first}] + [{second}] = {sum}" + (isDouble ? " (Дубль!)" : "") };

        foreach (var (seat, bet) in _diceSeatBets)
        {
            decimal returned;
            if (bet.DoubleBet)
                returned = isDouble ? bet.Stake * 4m : 0m;
            else
                returned = sum is 7 or 11 ? bet.Stake * 2m : sum is 2 or 3 or 12 ? 0m : bet.Stake;

            decimal delta = bet.Stake - returned;
            houseProfit += delta;
            string kind = bet.DoubleBet ? "Дубль" : "Прохід";
            lines.Add($"{GuestLabel(seat)} ({kind} {bet.Stake}): виплата {returned:0.##}");
        }

        CompleteRound(houseProfit, string.Join("\n", lines));
    }

    private void CompleteRound(decimal houseProfit, string log)
    {
        _roundSettled = true;
        _lastRoundProfit = houseProfit;
        _shiftProfit += houseProfit;
        _completedRounds++;
        _roundLog = log;

        SfxRequested?.Invoke(houseProfit >= 0 ? "payout" : "loss");

        AddCause(RoundRisk.ApplyRoundResult(_risk!, _riskBalance!.Outcome, _completedRounds, houseProfit));
        AddCause(_recovery!.RecordRound(_risk!, _completedRounds, _exposedThisRound));

        if (_completedRounds >= _roundLimit)
        {
            _shiftFinished = true;
            bool metTarget = _shiftProfit >= _profitTarget;
            AddCause(RoundRisk.ApplyShiftEnd(_risk!, _riskBalance.Outcome, metTarget));
            AddCause(_recovery.RecordCleanShift(_risk!, shiftIndex: _shiftIndex, metTarget));
            _ledger.RecordShiftPay(_shiftProfit, metTarget, _economy!);
            if (_luck is not null && _luck.Streak > 0)
            {
                var streakBonus = LuckStreakBonus.Calculate(_luck.Snapshot(), baseTipPerStreak: 2m);
                if (streakBonus.BonusTips > 0)
                    _ledger.RecordTip(streakBonus.BonusTips, _economy!, "Чайові за серію вдалих трюків.");
            }
            _report = _ledger.BuildReport();
        }

        if (PracticeTableMode is null)
            SaveCheckpoint();
    }

    private void SaveCheckpoint()
    {
        int nextShift = _shiftFinished && _shiftIndex + 1 < _progression!.Shifts.Length ? _shiftIndex + 1 : _shiftIndex;
        int rounds = _shiftFinished && nextShift != _shiftIndex ? 0 : _completedRounds;
        decimal profit = _shiftFinished && nextShift != _shiftIndex ? 0m : _shiftProfit;
        var cp = new ShiftCheckpoint(
            ShiftIndex: nextShift,
            Seed: Seed,
            CompletedRounds: rounds,
            CasinoProfit: profit,
            DealerBalance: _ledger.Balance,
            DealerLuck: _luck?.DealerLuck ?? 50,
            ClientLuck: _luck?.ClientLuck ?? 50,
            BossAnger: _risk?.Boss ?? 0,
            CrowdSuspicion: _risk?.Crowd ?? 0);
        CheckpointSaved?.Invoke(cp);
    }

    private void PeekBottom()
    {
        if (_paused || _bjRound is null)
            return;
        _peekedBottom = _bjRound.PeekBottomCard();
        SfxRequested?.Invoke("card");
        Render();
    }

    private void MoveBottomToTop()
    {
        if (_paused || _bjRound is null || _bjRound.Phase is not (RoundPhase.BetsClosed or RoundPhase.ClientTurns))
            return;
        _bjRound.MoveBottomCardToTop();
        _peekedBottom = _bjRound.PeekBottomCard();
        SfxRequested?.Invoke("deck");
        Render();
    }

    private void AttemptSwap()
    {
        if (_paused || _bjRound is not { Phase: RoundPhase.ClientTurns } || _timing is null)
            return;
        var snapshot = _bjRound.Snapshot();
        int seat = snapshot.ActiveSeat!.Value;
        QuietWindow window = _timing.WindowFor(_swapRepetitions++, extended: ExtendedTiming, gloves: false);
        if (window.Contains(_swapCursor))
        {
            _bjRound.ActWithBottomCard(seat);
            _luck?.RecordDealerMinigame(success: true);
            _peekedBottom = null;
            SfxRequested?.Invoke("success");
        }
        else
        {
            _luck?.RecordDealerMinigame(success: false);
            _exposedThisRound = true;
            AddCause(_risk!.Apply("failed-swap", $"swap-{_shiftIndex}-{_completedRounds}-{_swapRepetitions}"));
            SfxRequested?.Invoke("warning");
        }
        Render();
    }

    private void CycleRouletteSector()
    {
        if (_paused || _wheelRules is null)
            return;
        _selectedPocketIndex = (_selectedPocketIndex + 3) % RouletteGame.Wheel.Count;
        _wheelManip = new WheelManipulation(_wheelRules, WheelTool.Magnet, _selectedPocketIndex, radius: 2, assisted: ExtendedTiming);
        Render();
    }

    private void CycleDiceRim()
    {
        if (_paused || _diceInputRules is null)
            return;
        _selectedRim = (_selectedRim + 1) % 3;
        _dieOrientation = _dieOrientation.Turn(DieTurn.North);
        _diceThrow = new DiceThrowControl(_diceInputRules, _selectedRim, assisted: ExtendedTiming);
        Render();
    }

    private void PlaySlotLuck()
    {
        if (_paused || _luck is null || _luckGames is null || _luckGameUsedThisRound)
            return;
        _luckGameUsedThisRound = true;
        SlotSpinOutcome outcome = LuckMinigameEffects.SpinSlotMachine(_luck, LuckTarget.Dealer, _luckGames, _rng);
        _cause = string.IsNullOrEmpty(_cause)
            ? $"Автомат [{outcome.Reel1}|{outcome.Reel2}|{outcome.Reel3}]: {outcome.Luck.LastReason}"
            : $"{_cause}\nАвтомат [{outcome.Reel1}|{outcome.Reel2}|{outcome.Reel3}]: {outcome.Luck.LastReason}";
        SfxRequested?.Invoke("chips");
        Render();
    }

    private void PlayCoinLuck()
    {
        if (_paused || _luck is null || _luckGames is null || _luckGameUsedThisRound)
            return;
        _luckGameUsedThisRound = true;
        CoinFlipOutcome outcome = LuckMinigameEffects.FlipCoin(_luck, LuckTarget.Guests, guessHeads: true, _luckGames, _rng, guestSeat: 0);
        _cause = string.IsNullOrEmpty(_cause)
            ? $"Монетка: {outcome.Luck.LastReason}"
            : $"{_cause}\nМонетка: {outcome.Luck.LastReason}";
        SfxRequested?.Invoke("chips");
        Render();
    }

    private void AddCause(RiskChange? change)
    {
        if (change is { BossDelta: not 0 } or { CrowdDelta: not 0 })
        {
            string formatted = RiskSummary.FormatChange(change);
            _cause = string.IsNullOrEmpty(_cause) ? formatted : $"{_cause}\n{formatted}";
        }
    }

    private void Render()
    {
        string tableName = ShiftGamePlaylist.DisplayName(_activeGame);
        bool metTarget = _shiftProfit >= _profitTarget;
        int totalShifts = _progression?.Shifts.Length ?? 3;

        _heading.Text = _paused
            ? "Пауза · таймери зупинено"
            : !_shiftStarted
                ? "The House Always Wins"
                : _shiftFinished
                    ? (metTarget ? $"Зміна {_shiftIndex + 1}/{totalShifts} ({_shiftName}) — план виконано" : $"Зміна {_shiftIndex + 1}/{totalShifts} ({_shiftName}) — план не виконано")
                    : $"Зміна {_shiftIndex + 1}/{totalShifts} ({_shiftName}) · Стіл: {tableName}";

        if (!_shiftStarted)
        {
            _progress.Text = "Натисніть «Почати зміну», щоб відкрити стіл.";
            _cards.Text = "";
            _result.Text = "";
        }
        else
        {
            string luckText = _luck is null ? "" :
                $"    Удача круп'є {_luck.DealerLuck}/100 (серія x{_luck.Multiplier})" +
                string.Concat(_luck.GuestLuck.Select((luck, seat) => $" · {GuestLabel(seat)} {luck}/100"));
            _progress.Text =
                $"Раунди {_completedRounds}/{_roundLimit}    Прибуток {_shiftProfit:0.##}/{_profitTarget:0.##}    Гаманець {_ledger.Balance:0.##}" +
                $"\n{RiskSummary.FromService(_risk!).Headline} · {RiskAlertEvaluator.Evaluate(_risk!, _alerts!).StatusText}{luckText}" +
                (_peekedBottom is null ? "" : $"\nНижня карта колоди: {Rank(_peekedBottom.Rank)}{Suit(_peekedBottom.Suit)}");

            _cards.Text = !_roundActive
                ? $"Брифінг зміни «{_shiftName}»: ціль прибутку {_profitTarget:0.##}, раундів {_roundLimit}, гостей {_guests.Length}.\nНаступний стіл: {tableName}."
                : DescribeActiveTable();

            string ledgerSummary = _report is null ? "" :
                $"\nЖурнал зміни: зароблено +{_report.Earned:0.##} (баланс {_report.ClosingWallet:0.##})";
            _result.Text = string.IsNullOrEmpty(_roundLog)
                ? _cause + ledgerSummary
                : $"{_roundLog}\nПрибуток раунду: {_lastRoundProfit:+0.##;-0.##;0}{ledgerSummary}" + (string.IsNullOrEmpty(_cause) ? "" : $"\n{_cause}");
        }

        UpdateButtons();
    }

    private string DescribeActiveTable()
    {
        if (_activeGame == CasinoGameType.Blackjack && _bjRound is not null)
            return DescribeBlackjack(_bjRound.Snapshot());

        if (_activeGame == CasinoGameType.Roulette)
        {
            int pocket = RouletteGame.Wheel[_selectedPocketIndex];
            string bets = string.Join("\n", _rouletteSeatBets.Select(item =>
                $"{GuestLabel(item.Seat)}: {FormatRouletteBet(item.Bet)}"));
            string magnet = _wheelManip is null ? "" :
                $"\nМагніт → сектор {pocket} (±2) · Сила {_wheelManip.Strength}/3 · Заряд {_wheelManip.Charge * 100:0}% · Нагрів {_wheelManip.Heat * 100:0}%";
            return $"Європейська рулетка (0–36):\n{bets}{magnet}";
        }

        if (_activeGame == CasinoGameType.Dice)
        {
            string bets = string.Join("\n", _diceSeatBets.Select(item =>
                $"{GuestLabel(item.Seat)}: {(item.Bet.DoubleBet ? "Дубль" : "Прохід")} ({item.Bet.Stake})"));
            string throwInfo = _diceThrow is null ? "" :
                $"\nБортик {_selectedRim + 1} · Цільова грань {_dieOrientation.Top} · Сила {_diceThrow.Power * 100:0}% (ідеал {_diceThrow.IdealPower * 100:0}%, якість {_diceThrow.Quality}%)";
            return $"Стіл костей:\n{bets}{throwInfo}";
        }

        return "";
    }

    private void UpdateButtons()
    {
        bool activeUnsettled = _shiftStarted && !_shiftFinished && _roundActive && !_roundSettled;
        bool isBj = activeUnsettled && _activeGame == CasinoGameType.Blackjack && _bjRound is not null;
        bool isRoulette = activeUnsettled && _activeGame == CasinoGameType.Roulette;
        bool isDice = activeUnsettled && _activeGame == CasinoGameType.Dice;

        _advance.Text = !_shiftStarted
            ? "Почати зміну"
            : _shiftFinished
                ? (PracticeTableMode is null && _shiftIndex + 1 < _progression!.Shifts.Length ? $"Наступна зміна ({_shiftIndex + 2}/{_progression.Shifts.Length})" : "Завершити і в меню")
                : !_roundActive || _roundSettled
                    ? $"Наступний раунд ({ShiftGamePlaylist.DisplayName(_playlist[Math.Min(_completedRounds, _playlist.Length - 1)])})"
                    : _activeGame switch
                    {
                        CasinoGameType.Blackjack => _bjRound!.Phase switch
                        {
                            RoundPhase.BetsClosed => "Роздати карти",
                            RoundPhase.ClientTurns => $"Хід: {GuestLabel(_bjRound.Snapshot().ActiveSeat!.Value)}",
                            RoundPhase.DealerTurn => "Хід дилера",
                            RoundPhase.Settlements => "Підбити підсумок",
                            _ => "Далі"
                        },
                        CasinoGameType.Roulette => "Крутити колесо",
                        CasinoGameType.Dice => "Кинути кості",
                        _ => "Далі"
                    };

        _advance.Disabled = _paused;
        _peek.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = isBj && _bjRound!.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _reorderBtn.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _reorderBtn.Disabled = _paused;

        _sectorBtn.Visible = isRoulette;
        _sectorBtn.Disabled = _paused;
        _sectorBtn.Text = $"Сектор: {RouletteGame.Wheel[_selectedPocketIndex]}";
        _magnetBtn.Visible = isRoulette;
        _magnetBtn.Disabled = _paused;

        _rimBtn.Visible = isDice;
        _rimBtn.Disabled = _paused;
        _rimBtn.Text = $"Бортик {_selectedRim + 1} · Грань {_dieOrientation.Top}";
        _diceHoldBtn.Visible = isDice;
        _diceHoldBtn.Disabled = _paused;

        bool canLuckGame = _shiftStarted && !_shiftFinished && !_luckGameUsedThisRound && (!_roundActive || _roundSettled);
        _slotBtn.Visible = canLuckGame;
        _slotBtn.Disabled = _paused;
        _coinBtn.Visible = canLuckGame;
        _coinBtn.Disabled = _paused;

        _pause.Visible = _shiftStarted && !_shiftFinished;
        _pause.Text = _paused ? "Продовжити" : "Пауза";
        _menuBtn.Visible = true;
    }

    private string GuestLabel(int seat) =>
        seat >= 0 && seat < _guestNames.Length ? _guestNames[seat] : $"Гість {seat + 1}";

    private string DescribeBlackjack(RoundSnapshot round)
    {
        string dealer = Cards(round.DealerCards) + (round.DealerCardHidden ? " [прихована]" : "");
        if (round.DealerTotal is int dealerTotal)
            dealer += $" ({dealerTotal})";

        return $"Дилер: {dealer}\n" + string.Join("\n", round.Seats.Select(seat =>
            $"{GuestLabel(seat.Seat)}, ставка {seat.Stake:0.##}: {Cards(seat.Cards)}" +
            (seat.Cards.Count > 0 ? $" ({seat.Total})" : "")));
    }

    private static string FormatRouletteBet(RouletteBet bet) => bet.Type switch
    {
        RouletteBetType.Number => $"Число {bet.Number} ({bet.Stake})",
        RouletteBetType.Red => $"Червоне ({bet.Stake})",
        RouletteBetType.Black => $"Чорне ({bet.Stake})",
        RouletteBetType.Odd => $"Непарне ({bet.Stake})",
        RouletteBetType.Even => $"Парне ({bet.Stake})",
        RouletteBetType.FirstDozen => $"1-ша дюжина ({bet.Stake})",
        RouletteBetType.SecondDozen => $"2-га дюжина ({bet.Stake})",
        RouletteBetType.ThirdDozen => $"3-тя дюжина ({bet.Stake})",
        _ => $"{bet.Type} ({bet.Stake})"
    };

    private static string Cards(IReadOnlyList<Card> cards) =>
        string.Join("  ", cards.Select(card => $"{Rank(card.Rank)}{Suit(card.Suit)}"));

    private static string Rank(CardRank rank) => rank switch
    {
        CardRank.Ace => "Т",
        CardRank.Jack => "В",
        CardRank.Queen => "Д",
        CardRank.King => "К",
        _ => ((int)rank).ToString()
    };

    private static string Suit(CardSuit suit) => suit switch
    {
        CardSuit.Clubs => "♣",
        CardSuit.Diamonds => "♦",
        CardSuit.Hearts => "♥",
        _ => "♠"
    };

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"), JsonOpts)
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
