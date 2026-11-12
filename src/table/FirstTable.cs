using System.Text.Json;
using Godot;
using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable : PanelContainer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly Vector2 DeckPosition = new(128, 480);
    private static readonly string[] DiceRimNames = { "лівий", "дальній", "правий" };
    private static readonly DieOrientation[] DiceRimFaces =
    {
        DieOrientation.Standard, DieOrientation.Standard.Turn(DieTurn.North),
        DieOrientation.Standard.Turn(DieTurn.North).Turn(DieTurn.North)
    };

    [Export] public int Seed { get; set; } = 19;

    public event Action? ExitToMenuRequested;
    public event Action<ShiftCheckpoint>? CheckpointSaved;
    public event Action<string>? SfxRequested;

    public bool ExtendedTiming { get; set; }
    public CasinoGameType? PracticeTableMode { get; set; }
    public bool IsTraining { get; set; }
    private bool ShowGuidance => IsTraining || PracticeTableMode is not null;
    private bool HasNextShift => !IsTraining && PracticeTableMode is null &&
        _progression is not null && _shiftIndex + 1 < _progression.Shifts.Length;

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

    // Active round state
    private CasinoGameType _activeGame = CasinoGameType.Blackjack;
    private BlackjackRound? _bjRound;
    private RouletteGame? _roulette;
    private RouletteInfluencePlanner? _wheelPlanner;
    private WheelInputRules? _wheelRules;
    private WheelManipulation? _wheelManip;
    private bool _magnetHeld;
    private int _selectedPocketIndex;
    private int _recommendedPocketIndex;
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
        BindTableLayout();
        EnsureConfigsLoaded();
        Render();
        _advance.GrabFocus();
    }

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

    public override void _Process(double delta)
    {
        if (_interlude is not null || _paused || !_shiftStarted || _shiftFinished)
            return;

        if (_magnetQualified && _roundActive && !_roundSettled && _activeGame == CasinoGameType.Roulette && _wheelManip is { Result: null })
        {
            _wheelManip.Tick(delta, _magnetHeld, _paused);
            ShowMagnetPlanning();
        }

        if (_diceQualified && _roundActive && !_roundSettled && _activeGame == CasinoGameType.Dice && _diceThrow is { Result: null })
        {
            _diceThrow.Tick(delta, _diceHeld, _paused);
            ShowDicePlanning();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
            _magnetHeld = _diceHeld = false;
    }

    public override void _Input(InputEvent input)
    {
        if (_interlude is not null || _detailsDialog.Visible || _diceRulesDialog.Visible || _luckHelpDialog.Visible ||
            input is not InputEventKey { Keycode: Key.Space } key)
            return;

        // Own both press and release so the focused button cannot advance a second time.
        GetViewport().SetInputAsHandled();
        if (key.Pressed && !key.Echo && !_paused)
            Advance();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (_interlude is not null || _luckHelpDialog.Visible)
            return;

        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && _shiftStarted)
        {
            TogglePause();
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
        foreach (var cv in _cardViews.Values)
            cv.SetPaused(_paused);
        _handActor.SetPaused(_paused);
        _wheelView.SetPaused(_paused);
        _diceActor.SetPaused(_paused);
        foreach (var stack in _chipStacks)
            stack.SetPaused(_paused);
        Render();
        (_paused ? _pause : _advance).GrabFocus();
    }

    public void Advance()
    {
        if (_paused || _interlude is not null)
            return;

        EnsureConfigsLoaded();

        if (!_shiftStarted)
        {
            StartNewCampaign(0);
            return;
        }

        if (_shiftFinished)
        {
            if (!HasNextShift)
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
                SettleDice(useBounce: false);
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

    private void StartNextRound()
    {
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        // Resume and uninterrupted play must draw the same bets and outcomes.
        int roundSeed = unchecked(Seed + _shiftIndex * 101 + _completedRounds * 397);
        _rng = new SeededRandom(roundSeed);
        _bets = new SeededRandom(~roundSeed);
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
        _magnetQualified = false;
        _diceQualified = false;
        _knownTopCard = null;
        _trickAttempts = 0;
        CaptureRoundLuck();
        ClearCards();

        SfxRequested?.Invoke("chips");

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                _bjRound = PrepareBlackjack();
                break;

            case CasinoGameType.Roulette:
                _roulette = new RouletteGame(_rng, bank: 5000);
                _rouletteSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    RouletteBet bet = GuestTableBets.ChooseRouletteBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _roulette.AddBet(bet.Type, bet.Stake, bet.Number);
                    _rouletteSeatBets.Add((seat, bet));
                }
                _recommendedPocketIndex = ShowGuidance ? FindRecommendedPocket(_roulette.Bets) : 0;
                _selectedPocketIndex = _recommendedPocketIndex;
                _wheelManip = new WheelManipulation(_wheelRules!, WheelTool.Magnet, _selectedPocketIndex, radius: MagnetRadius, assisted: ExtendedTiming);
                _wheelView.ResetSpin();
                ShowMagnetPlanning();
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
                ShowDicePlanning();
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
                break;
            case RoundPhase.ClientTurns:
                var snapshot = _bjRound.Snapshot();
                int seat = snapshot.ActiveSeat!.Value;
                _bjRound.Act(seat, DecideBlackjack(snapshot.Seats[seat], snapshot.DealerCards[0]));
                break;
            case RoundPhase.DealerTurn:
                _bjRound.StepDealer();
                break;
            case RoundPhase.Settlements:
                _lastBjPayouts = _bjRound.Settle();
                decimal profit = _lastBjPayouts.Sum(p => p.CasinoProfit);
                CompleteRound(profit, string.Join(" · ", _lastBjPayouts.Select(p =>
                    $"{GuestLabel(p.Seat)}: +{p.Returned:0.##}")));
                break;
        }
    }

    private void SettleRoulette()
    {
        if (_roulette is null || _wheelManip is null || _wheelPlanner is null)
            return;

        WheelGestureResult? gesture = _magnetQualified ? _wheelManip.Finish() : null;
        int centerPocket = RouletteGame.Wheel[_selectedPocketIndex];
        bool magnetApplied = false;
        if (gesture is { Strength: > 0 })
        {
            RouletteInfluencePreview preview = _wheelPlanner.Preview(_roulette.Bets, centerPocket, radius: MagnetRadius, strength: gesture.Strength);
            if (preview.Legal)
            {
                int steered = _wheelPlanner.PickWeightedPocket(preview, _rng);
                _roulette.SteerNextSpin(steered);
                magnetApplied = true;
                UseTrickResult("Магніт");
                if (!gesture.Exposed)
                    RecordQuietTrick();
            }
        }
        if (gesture is { Exposed: true })
        {
            RecordTrickFailure("magnet-overheat", $"mag-{_shiftIndex}-{_completedRounds}", "Магніт перегрівся.");
            SfxRequested?.Invoke("warning");
        }
        else if (gesture is { Strength: 0, Charge: < 1 })
        {
            RecordTrickFailure("noticed-trick", $"mag-{_shiftIndex}-{_completedRounds}", "Імпульс магніту промахнувся.");
            SfxRequested?.Invoke("warning");
        }

        if (!magnetApplied && _roundLuck.RollsInfluence(_rng))
        {
            int pocket = PickLuckyResult(() => _rng.NextInt(RouletteGame.Wheel.Count),
                number => -_roulette.Bets.Sum(bet => RouletteGame.ReturnFor(bet, number)), "номер на колесі");
            _roulette.SteerNextSpin(pocket);
        }
        _lastRouletteResult = _roulette.Spin();
        _wheelView.SpinToResult(_lastRouletteResult.Number);
        decimal houseProfit = _lastRouletteResult.Staked - _lastRouletteResult.Returned;
        string color = _lastRouletteResult.Number == 0 ? "Зелене" : RouletteGame.IsRed(_lastRouletteResult.Number) ? "Червоне" : "Чорне";
        string outcomes = string.Join("\n", _rouletteSeatBets.Select(entry =>
        {
            int returned = RouletteGame.ReturnFor(entry.Bet, _lastRouletteResult.Number);
            string result = returned > 0 ? $"виплата {returned}" : "втрата ставки";
            return $"{GuestLabel(entry.Seat)} · {FormatRouletteBet(entry.Bet)} · {result}";
        }));
        CompleteRound(houseProfit, $"Випало {_lastRouletteResult.Number} ({color}) · Ставки {_lastRouletteResult.Staked}, виплати {_lastRouletteResult.Returned}\n{outcomes}");
    }

    private void SettleDice(bool useBounce)
    {
        if (_diceThrow is null || _dicePlanner is null)
            return;

        DiceThrowResult? gesture = useBounce && _diceQualified ? _diceThrow.Release() : null;
        int first, second;
        if (gesture is { Thrown: true, Quality: > 0 })
        {
            DiceBouncePreview preview = _dicePlanner.Preview(_dieOrientation, gesture.Quality);
            (first, second) = _dicePlanner.RollPrepared(preview, _rng);
            UseTrickResult("Відскок");
        }
        else
        {
            (first, second) = RollDiceWithLuck();
        }

        if (gesture is { Exposed: true } or { Thrown: false } or { Quality: 0 })
        {
            RecordTrickFailure("dice-exposed", $"dice-{_shiftIndex}-{_completedRounds}", "Керований відскок зірвався.");
            SfxRequested?.Invoke("warning");
        }
        else if (gesture is not null)
            RecordQuietTrick();

        _diceActor.PlayRollResult(first, second);
        int sum = first + second;
        bool isDouble = first == second;
        decimal houseProfit = 0m;
        var outcomes = new List<string>();
        foreach (var (seat, bet) in _diceSeatBets)
        {
            decimal returned = DiceTableOdds.Returned(bet, first, second);
            houseProfit += bet.Stake - returned;
            string result = returned == 0 ? "втрата ставки" : returned == bet.Stake ? "повернення" : $"виплата {returned:0.##}";
            outcomes.Add($"{GuestLabel(seat)}: {result}");
        }

        CompleteRound(houseProfit, $"{first} + {second} = {sum}" + (isDouble ? " · Дубль" : "") + $" · {string.Join(" · ", outcomes)}");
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

        SaveCheckpoint();
    }

    private void SaveCheckpoint()
    {
        if (IsTraining || PracticeTableMode is not null)
            return;

        int nextShift = _shiftFinished && _shiftIndex + 1 < _progression!.Shifts.Length ? _shiftIndex + 1 : _shiftIndex;
        int rounds = _shiftFinished && nextShift != _shiftIndex ? 0 : _completedRounds;
        decimal profit = _shiftFinished && nextShift != _shiftIndex ? 0m : _shiftProfit;
        CheckpointSaved?.Invoke(new ShiftCheckpoint(
            nextShift, Seed, rounds, profit, _ledger.Balance,
            _luck?.DealerLuck ?? 50, _luck?.ClientLuck ?? 50, _risk?.Boss ?? 0, _risk?.Crowd ?? 0,
            StartsNewShift: nextShift != _shiftIndex,
            GuestLuck: nextShift == _shiftIndex ? _luck?.GuestLuck.ToArray() : null,
            LuckGameUsed: nextShift == _shiftIndex && _luckGameUsedThisRound,
            CleanRoundStreak: nextShift == _shiftIndex ? _recovery!.CleanRoundStreak : 0,
            TrickStreak: nextShift == _shiftIndex ? _luck!.Streak : 0));
    }

    private void PeekBottom()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.BetsClosed or RoundPhase.ClientTurns } round)
            return;
        OpenTrick("Підглянути нижню карту", "Підглянути", () =>
        {
            _peekedBottom = round.PeekBottomCard();
            _handActor.PlayPeek(DeckPosition);
            _cause = "Підглядання вдалося. Нижню карту видно біля колоди.";
            SfxRequested?.Invoke("card");
        });
    }

    private void MoveBottomToTop()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.BetsClosed or RoundPhase.ClientTurns } round)
            return;
        OpenTrick("Перекласти нижню карту нагору", "Перекласти карту", () =>
        {
            round.MoveBottomCardToTop();
            _knownTopCard = _peekedBottom;
            _peekedBottom = null;
            _handActor.PlaySwap(DeckPosition);
            _cause = "Нижню карту перекладено нагору.";
            SfxRequested?.Invoke("deck");
        });
    }

    private void AttemptSwap()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.ClientTurns } round)
            return;
        int seat = round.Snapshot().ActiveSeat!.Value;
        OpenTrick($"Підміна карти · {GuestLabel(seat)}", "Підмінити карту", () =>
        {
            round.ActWithBottomCard(seat);
            _peekedBottom = null;
            _cause = $"Підміна вдалася. {GuestLabel(seat)} отримує нижню карту.";
            RecordQuietTrick();
            SfxRequested?.Invoke("success");
        }, exposureEvent: "failed-swap");
    }

    private void PrepareMagnet()
    {
        if (!CanPrepareTrick(CasinoGameType.Roulette) || _magnetQualified)
            return;
        OpenTrick("Підготувати магніт", "До колеса", () =>
        {
            _magnetQualified = true;
            _cause = ShowGuidance ? "Магніт підготовлено. Стежте за підказкою біля колеса." : "Магніт підготовлено.";
            ShowMagnetPlanning();
        });
    }

    private void PrepareDice()
    {
        if (!CanPrepareTrick(CasinoGameType.Dice) || _diceQualified)
            return;
        OpenTrick("Підготувати керований відскок", "До костей", () =>
        {
            _diceQualified = true;
            _cause = "Відскок готовий.";
            ShowDicePlanning();
        });
    }

    private void SelectRouletteSector(int index)
    {
        if (!CanPrepareTrick(CasinoGameType.Roulette) || _magnetQualified || _wheelRules is null)
            return;
        _selectedPocketIndex = index;
        _wheelManip = new WheelManipulation(_wheelRules, WheelTool.Magnet, _selectedPocketIndex, radius: MagnetRadius, assisted: ExtendedTiming);
        ShowMagnetPlanning();
        Render();
    }

    private void ShowMagnetPlanning()
    {
        if (_wheelManip is not { } gesture)
            return;

        _wheelView.ConfigurePlanning(_selectedPocketIndex, MagnetRadius, gesture, _magnetQualified);
        UpdateMagnetImpact(gesture);
    }

    private void SelectDiceRim(int rim)
    {
        if (!CanPrepareTrick(CasinoGameType.Dice) || _diceQualified || _diceInputRules is null || rim == _selectedRim)
            return;
        _selectedRim = rim;
        _dieOrientation = DiceRimFaces[rim];
        _diceThrow = new DiceThrowControl(_diceInputRules, rim, assisted: ExtendedTiming);
        ShowDicePlanning();
        Render();
    }

    private void ShowDicePlanning()
    {
        if (_diceThrow is { } aim && _diceInputRules is { } rules)
            _diceActor.SetAimState(aim.Rim, _dieOrientation.Top, (float)aim.Power, (float)aim.IdealPower,
                (float)aim.ReleaseBand, aim.Power >= rules.ExposurePower, _diceHeld, _diceQualified);
    }

    private void ReleaseDice()
    {
        bool wasHeld = _diceHeld;
        _diceHeld = false;
        if (wasHeld && _diceQualified && CanPrepareTrick(CasinoGameType.Dice))
        {
            SettleDice(useBounce: true);
            Render();
        }
    }

    private void AddCause(RiskChange? change)
    {
        if (change is { BossDelta: not 0 } or { CrowdDelta: not 0 })
        {
            string formatted = RiskSummary.FormatChange(change);
            _cause = string.IsNullOrEmpty(_cause) ? formatted : $"{_cause} · {formatted}";
        }
    }

    private void ClearCards()
    {
        _handActor.ResetMotion();
        foreach (CardView view in _cardViews.Values)
            view.QueueFree();
        _cardViews.Clear();
        if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void SyncVisualCards(RoundSnapshot round)
    {
        var keep = new HashSet<string>();
        bool handMoved = false;

        for (int s = 0; s < round.Seats.Count; s++)
        {
            SeatSnapshot seat = round.Seats[s];
            Vector2 cardOrigin = _seatLayouts[s].Portrait + SeatOffset(s) + new Vector2(-96, 146);
            for (int c = 0; c < seat.Cards.Count; c++)
            {
                string key = $"g-{s}-{c}";
                keep.Add(key);
                PlaceCard(key, seat.Cards[c], cardOrigin + new Vector2(c * 37, 0), c * 0.05, ref handMoved);
            }
        }

        // Dealer cards centered at y = 466
        int dealerSlots = round.DealerCards.Count + (round.DealerCardHidden ? 1 : 0);
        float dealerBaseX = 640 - (dealerSlots * 46) / 2f - 20;
        for (int c = 0; c < round.DealerCards.Count; c++)
        {
            string key = $"d-{c}";
            keep.Add(key);
            PlaceCard(key, round.DealerCards[c], new Vector2(dealerBaseX + c * 46, 466), c * 0.06, ref handMoved);
        }
        if (round.DealerCardHidden)
        {
            string key = $"d-{round.DealerCards.Count}";
            keep.Add(key);
            PlaceCard(key, null, new Vector2(dealerBaseX + round.DealerCards.Count * 46, 466), 0.12, ref handMoved);
        }

        foreach (string stale in _cardViews.Keys.Where(k => !keep.Contains(k)).ToArray())
        {
            _cardViews[stale].QueueFree();
            _cardViews.Remove(stale);
        }

        if (_peekedBottom is { } peeked && _bjRound?.IsCardInDeck(peeked) != true)
            _peekedBottom = null;

        if (_peekedBottom is not null)
        {
            if (_peekCardView is null)
            {
                _peekCardView = new CardView(_peekedBottom) { Position = DeckPosition + new Vector2(61, 23), Scale = new Vector2(0.78f, 0.78f) };
                _cardsLayer.AddChild(_peekCardView);
            }
            else
            {
                _peekCardView.SetFace(_peekedBottom);
            }
        }
        else if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void PlaceCard(string key, Card? face, Vector2 target, double delay, ref bool handMoved)
    {
        if (!_cardViews.TryGetValue(key, out CardView? view))
        {
            view = new CardView(face);
            _cardsLayer.AddChild(view);
            _cardViews[key] = view;
            view.Place(target, appear: true, paused: _paused, origin: DeckPosition, delay: handMoved ? delay : 0);
            if (!handMoved)
            {
                handMoved = true;
                _handActor.PlayDeal(DeckPosition, target);
                _handActor.SetPaused(_paused);
                SfxRequested?.Invoke("card");
            }
        }
        else
        {
            bool flipped = view.SetFace(face);
            view.Place(target, appear: flipped, paused: _paused, origin: view.Position, delay: 0, flip: flipped);
            if (flipped)
                SfxRequested?.Invoke("card");
        }
    }

    private void Render()
    {
        string tableName = ShiftGamePlaylist.DisplayName(_activeGame);
        int totalShifts = _progression?.Shifts.Length ?? 3;

        _heading.Text = _paused
            ? "Пауза · таймери та анімації зупинено"
            : !_shiftStarted
                ? "The House Always Wins"
                : IsTraining ? (_shiftFinished ? "Навчальну зміну завершено" : $"Навчальна зміна · {tableName}")
                : _shiftFinished ? $"Зміна {_shiftIndex + 1}/{totalShifts} · Підсумок"
                : PracticeTableMode is not null ? $"Проба · {tableName}"
                : $"Зміна {_shiftIndex + 1}/{totalShifts} · {_shiftName} · {tableName}";

        if (_shiftStarted && _risk is not null && _luck is not null)
        {
            _tableHud.ShowValues(_completedRounds, _roundLimit, _shiftProfit, _profitTarget, _ledger.Balance,
                _luck.DealerLuck, _luck.Multiplier, CurrentRoundLuck());
            RiskAlertSnapshot alert = RiskAlertEvaluator.Evaluate(_risk, _alerts!);
            _bossGauge.Update(_risk.Boss, _risk.Maximum, alert.BossLevel);
            _crowdGauge.Update(_risk.Crowd, _risk.Maximum, alert.CrowdLevel);

            int mood = _exposedThisRound || _risk.Crowd >= 65 ? 2 : _risk.Crowd >= 30 ? 1 : 0;
            RoundSnapshot? bjSnap = _activeGame == CasinoGameType.Blackjack && _roundActive ? _bjRound?.Snapshot() : null;
            bool diceBetsVisible = _activeGame == CasinoGameType.Dice && _roundActive;

            for (int seat = 0; seat < 3; seat++)
            {
                bool present = seat < _guests.Length;
                _portraits[seat].Visible = present;
                _seatPlates[seat].Visible = present;
                _chipStacks[seat].Visible = present;
                if (!present)
                    continue;

                SeatLayout layout = _seatLayouts[seat];
                Vector2 offset = SeatOffset(seat);
                _portraits[seat].Position = layout.Portrait + offset;
                _portraits[seat].SetMood(mood);
                _seatPlates[seat].Position = layout.Plate + offset;
                bool hasRoundInfo = diceBetsVisible || bjSnap is not null ||
                    _activeGame == CasinoGameType.Roulette && _roundActive;
                Vector2 extraLine = hasRoundInfo ? new Vector2(0, 12) : Vector2.Zero;
                _seatPlates[seat].Size = layout.PlateSize + extraLine;
                _seatLabels[seat].Size = layout.LabelSize + extraLine;
                _chipStacks[seat].Position = layout.Chips + offset;

                bool activeSeat = bjSnap?.ActiveSeat == seat;
                var plateStyle = NoirTheme.PanelStyle(new Color(activeSeat ? "261e12f0" : "12101ae8"), 0);
                plateStyle.BorderColor = activeSeat ? new Color("f4c553") : new Color("6b5630cc");
                plateStyle.BorderWidthBottom = activeSeat ? 3 : 1;
                _seatPlates[seat].AddThemeStyleboxOverride("panel", plateStyle);

                int guestLuck = seat < _luck.GuestLuck.Count ? _luck.GuestLuck[seat] : 50;
                string extra = "";
                int chips = 0;
                if (bjSnap is not null && seat < bjSnap.Seats.Count)
                {
                    SeatSnapshot s = bjSnap.Seats[seat];
                    chips = Math.Clamp((int)(s.Stake / 3m), 1, 10);
                    extra = $"\nСтавка {s.Stake:0.##}" + (s.Cards.Count > 0 ? $" · {s.Total} очок" : "");
                }
                else if (_activeGame == CasinoGameType.Roulette && seat < _rouletteSeatBets.Count && _roundActive)
                {
                    var bet = _rouletteSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $"\n{FormatRouletteBet(bet)}";
                }
                else if (diceBetsVisible && seat < _diceSeatBets.Count)
                {
                    var bet = _diceSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $"\n{(bet.DoubleBet ? "Дубль (пара ×4)" : "Прохід (7, 11 ×2)")} · ставка {bet.Stake}";
                }

                _chipStacks[seat].SetCount(chips);
                _seatLabels[seat].Text = $"{GuestLabel(seat)} · Удача {guestLuck}/100{extra}";
            }

            // Center visual mode
            bool showBj = _roundActive && _activeGame == CasinoGameType.Blackjack && bjSnap is not null;
            bool showWheel = _roundActive && _activeGame == CasinoGameType.Roulette;
            bool showDice = _roundActive && _activeGame == CasinoGameType.Dice;

            _wheelView.Visible = showWheel;
            _trickImpact.Visible = !_roundSettled && !_shiftFinished &&
                (showWheel && (ShowGuidance || _magnetQualified) || showDice && ShowGuidance);
            if (showDice && ShowGuidance && _trickImpact.Visible)
                UpdateDiceImpact();
            _diceActor.Visible = showDice;
            _cardsLayer.Visible = showBj;
            _deck.Visible = _deckLabel.Visible = showBj;
            _dealerBadgePanel.Visible = showBj;

            if (showBj)
            {
                SyncVisualCards(bjSnap!);
                _dealerTotalBadge.Text = bjSnap!.DealerTotal is int dt ? $"Рука дилера: {dt}"
                    : bjSnap.DealerCards.Count > 0 ? "Рука дилера (1 карта прихована)"
                    : ShowGuidance ? "Ставки прийнято. Роздайте карти." : "Ставки прийнято";
            }

            _briefingPanel.Visible = !_roundActive || _shiftFinished;
            if (_shiftFinished && _report is not null)
                _briefingPanel.ShowResult(_shiftName, _shiftProfit, _profitTarget, _report);
            else if (!_roundActive)
                _briefingPanel.ShowBriefing(_shiftName, _profitTarget, _roundLimit, tableName, IsTraining);

            UpdateTableHelp(bjSnap);

            bool showResult = !string.IsNullOrEmpty(_roundLog);
            string profit = $"Прибуток: {_lastRoundProfit:+0.##;-0.##;0}";
            _resultDetails.Visible = showResult;
            _toastLabel.Size = new Vector2(showResult ? 1062 : 1200, 38);
            if (showResult)
            {
                string outcome = showWheel ? _roundLog.Split(" · ", 2)[0] : _roundLog;
                _toastLabel.Text = $"{outcome}   ·   {profit}";
                _detailsDialog.DialogText = $"{_roundLog}\n{profit}\n\n{_roundLuckNote}" +
                    (string.IsNullOrEmpty(_cause) ? "" : $"\n\n{_cause}");
            }
            else
            {
                _toastLabel.Text = !string.IsNullOrEmpty(_cause) ? _cause
                    : !ShowGuidance ? ""
                    : showBj && bjSnap!.Phase is (RoundPhase.BetsClosed or RoundPhase.ClientTurns) ? "Трюк відкриває випадкову вправу."
                    : showDice ? "Можна кинути одразу або підготувати відскок."
                    : showWheel ? "Можна крутити одразу або підготувати магніт."
                    : "Пробіл — дія раунду. Esc — пауза.";
            }
            _noticePanel.Visible = showResult || !string.IsNullOrEmpty(_toastLabel.Text);
        }

        UpdateButtons();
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
                ? (HasNextShift ? $"Наступна зміна ({_shiftIndex + 2}/{_progression!.Shifts.Length})" : "Завершити і в меню")
                : IsTraining && !_roundActive && _completedRounds == 0 ? "Почати навчальну зміну"
                : !_roundActive || _roundSettled
                    ? $"Наступний раунд · {ShiftGamePlaylist.DisplayName(_playlist[Math.Min(_completedRounds, _playlist.Length - 1)])}"
                    : _activeGame switch
                    {
                        CasinoGameType.Blackjack => _bjRound!.Phase switch
                        {
                            RoundPhase.BetsClosed => "Роздати карти",
                            RoundPhase.ClientTurns => $"Зіграти хід гостя · {GuestLabel(_bjRound.Snapshot().ActiveSeat!.Value)}",
                            RoundPhase.DealerTurn => "Зіграти хід круп'є",
                            RoundPhase.Settlements => "Підбити підсумок",
                            _ => "Далі"
                        },
                        CasinoGameType.Roulette => "Крутити колесо",
                        CasinoGameType.Dice => "Кинути без трюку",
                        _ => "Далі"
                    };

        _advance.Disabled = _paused;
        _advance.Icon = isDice ? _diceActionIcon : null;
        _peek.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = isBj && _bjRound!.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _reorderBtn.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _reorderBtn.Disabled = _paused;

        bool choosingSector = isRoulette && !_paused && !_magnetQualified;
        _wheelView.SetSelectionEnabled(choosingSector);
        _recommendedSectorButton.Visible = ShowGuidance && isRoulette && !_magnetQualified;
        _recommendedSectorButton.Disabled = !choosingSector;
        if (_recommendedSectorButton.Visible)
            _recommendedSectorButton.Text = $"До рекомендованого сектора {RouletteGame.Wheel[_recommendedPocketIndex]}";
        _magnetBtn.Visible = isRoulette;
        _magnetBtn.Disabled = _paused;
        _magnetBtn.Text = _magnetQualified ? "Магніт (тримати)" : "Підготувати магніт";

        for (int rim = 0; rim < _rimButtons.Length; rim++)
        {
            _rimButtons[rim].Visible = isDice;
            _rimButtons[rim].Disabled = _paused || _diceQualified;
            _rimButtons[rim].SetPressedNoSignal(rim == _selectedRim);
        }
        _diceRulesButton.Visible = isDice;
        _diceHoldBtn.Visible = isDice;
        _diceHoldBtn.Disabled = _paused;
        _diceHoldBtn.Text = _diceQualified ? "Утримати для відскоку" : "Підготувати відскок";

        bool showLuckGames = _shiftStarted && !_shiftFinished && !_luckGameUsedThisRound && (!_roundActive || _roundSettled);
        _slotBtn.Visible = showLuckGames;
        _slotBtn.Disabled = _paused;
        _coinBtn.Visible = showLuckGames;
        _coinBtn.Disabled = _paused;

        _pause.Visible = _shiftStarted && !_shiftFinished;
        _pause.Icon = _paused ? _resumeIcon : _pauseIcon;
        _pause.Text = _paused ? "Продовжити" : "Пауза";
        _exerciseButton.Visible = PracticeTableMode is null && _shiftStarted && !_shiftFinished &&
            (!_roundActive || _roundSettled);
        _exerciseButton.Disabled = _paused;
        if (_exerciseButton.Visible)
            _exerciseButton.Text = $"Вправа: {RoundExercise.Title}";

        _luckHelpButton.Visible = _shiftStarted;
        _menuBtn.Visible = true;
    }

    private string GuestLabel(int seat) =>
        seat >= 0 && seat < _guestNames.Length ? _guestNames[seat] : $"Гість {seat + 1}";

    private static string FormatRouletteBet(RouletteBet bet) => bet.Type switch
    {
        RouletteBetType.Number => $"Число {bet.Number} ({bet.Stake})",
        RouletteBetType.Red => $"Червоне ({bet.Stake})",
        RouletteBetType.Black => $"Чорне ({bet.Stake})",
        RouletteBetType.Odd => $"Непарне ({bet.Stake})",
        RouletteBetType.Even => $"Парне ({bet.Stake})",
        RouletteBetType.Low => $"1–18 ({bet.Stake})",
        RouletteBetType.High => $"19–36 ({bet.Stake})",
        RouletteBetType.FirstDozen => $"Дюжина 1–12 ({bet.Stake})",
        RouletteBetType.SecondDozen => $"Дюжина 13–24 ({bet.Stake})",
        RouletteBetType.ThirdDozen => $"Дюжина 25–36 ({bet.Stake})",
        _ => $"{bet.Type} ({bet.Stake})"
    };

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"), JsonOpts)
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
