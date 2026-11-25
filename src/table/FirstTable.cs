using System.Text.Json;
using Godot;
using House.Clients;
using House.Core;
using House.Risk;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable : PanelContainer
{
    [Export] public int Seed { get; set; } = 19;

    private Label _heading = null!;
    private Label _progress = null!;
    private Label _cards = null!;
    private Label _result = null!;
    private Button _advance = null!;
    private Button _peek = null!;
    private Button _swap = null!;
    private Button _pause = null!;
    private BlackjackShift? _shift;
    private CasinoGameType[] _playlist = Array.Empty<CasinoGameType>();
    private TimingConfig? _timing;
    private EconomySettings? _economy;
    private DealerLedger _ledger = new();
    private MoneyReport? _report;
    private LuckState? _luck;
    private RiskService? _risk;
    private RegularClient[] _guests = Array.Empty<RegularClient>();
    private ShiftRiskBalance? _riskBalance;
    private RiskRecoveryTracker? _recovery;
    private RiskAlertThresholds? _alerts;
    private bool _exposedThisRound;
    private IRandom? _bets;
    private RoundResult? _lastResult;
    private Card? _peekedBottom;
    private double _swapCursor;
    private int _swapRepetitions;
    private string _cause = "";
    private bool _paused;

    public override void _Ready()
    {
        _heading = GetNode<Label>("Content/Heading");
        _progress = GetNode<Label>("Content/Progress");
        _cards = GetNode<Label>("Content/Cards");
        _result = GetNode<Label>("Content/Result");
        _advance = GetNode<Button>("Content/Actions/Advance");
        _peek = GetNode<Button>("Content/Actions/Peek");
        _swap = GetNode<Button>("Content/Actions/Swap");
        _pause = GetNode<Button>("Content/Actions/Pause");
        _advance.Pressed += Advance;
        _peek.Pressed += PeekBottom;
        _swap.Pressed += AttemptSwap;
        _pause.Pressed += TogglePause;
        Render();
        _advance.GrabFocus();
    }

    public override void _Process(double delta)
    {
        if (!_paused && _shift is { Finished: false } && _timing is not null)
            _swapCursor = (_swapCursor + delta / _timing.SwapDuration) % 1.0;
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && _shift is not null)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void TogglePause()
    {
        if (_shift is null || _shift.Finished)
            return;

        _paused = !_paused;
        Render();
        (_paused ? _pause : _advance).GrabFocus();
    }

    private void Advance()
    {
        if (_paused)
            return;

        if (_shift is null)
        {
            var settings = Read<ShiftSettings>("core/config/first-shift.json");
            _shift = new BlackjackShift(settings, new SeededRandom(Seed));
            _playlist = ShiftGamePlaylist.Generate(settings.RoundLimit, new SeededRandom(Seed ^ 0x5A));
            _timing = Read<TimingConfig>("table/config/timing.json");
            _economy = Read<EconomySettings>("core/config/economy.json");
            _luck = new LuckState(Read<LuckConfig>("clients/config/luck.json"), guestCount: settings.GuestCount);
            _guests = Read<ShiftGuestRoster>("clients/config/shift-guests.json").ForShift(0).Guests
                .Select(guest => new RegularClient(guest.ToSettings()))
                .ToArray();
            if (_guests.Length != settings.GuestCount)
                throw new InvalidOperationException("The first shift guest roster does not match the table seats.");
            _riskBalance = Read<ShiftRiskBalance>("risk/config/shift-balance.json");
            _risk = _riskBalance.StartShift(Read<RiskSettings>("risk/config/first-shift.json"), shiftIndex: 0);
            _recovery = new RiskRecoveryTracker(_riskBalance.Recovery);
            _alerts = Read<RiskAlertThresholds>("risk/config/alerts.json");
            _bets = new SeededRandom(~Seed);
            _report = null;
            _peekedBottom = null;
            _swapRepetitions = 0;
        }
        else if (_shift.Finished)
        {
            _shift = null;
            _report = null;
            _peekedBottom = null;
        }
        else if (_shift.CurrentRound is null or { Phase: RoundPhase.Reaction })
        {
            var round = _shift.StartRound();
            for (int seat = 0; seat < _shift.Settings.GuestCount; seat++)
                round.PlaceBet(seat, _guests[seat].ChooseStake(_bets!));
            round.CloseBets();
            _exposedThisRound = false;
            _lastResult = null;
            _peekedBottom = null;
            _cause = "";
        }
        else
        {
            var round = _shift.CurrentRound;
            switch (round.Phase)
            {
                case RoundPhase.BetsClosed:
                    round.DealInitialCards();
                    break;
                case RoundPhase.ClientTurns:
                    var snapshot = round.Snapshot();
                    int seat = snapshot.ActiveSeat!.Value;
                    round.Act(seat, _guests[seat].Decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
                    break;
                case RoundPhase.DealerTurn:
                    round.StepDealer();
                    break;
                case RoundPhase.Settlements:
                    _lastResult = _shift.FinishRound();
                    AddCause(RoundRisk.ApplyRoundResult(_risk!, _riskBalance!.Outcome, _lastResult.Number, _lastResult.CasinoProfit));
                    AddCause(_recovery!.RecordRound(_risk!, _lastResult.Number, _exposedThisRound));
                    if (_shift.Finished)
                    {
                        AddCause(RoundRisk.ApplyShiftEnd(_risk!, _riskBalance.Outcome, _shift.MetTarget));
                        AddCause(_recovery.RecordCleanShift(_risk!, shiftIndex: 0, _shift.MetTarget));
                        _ledger.RecordShiftPay(_shift.Profit, _shift.MetTarget, _economy!);
                        _report = _ledger.BuildReport();
                    }
                    break;
            }
        }
        Render();
    }

    private void PeekBottom()
    {
        if (_paused || _shift?.CurrentRound is not { } round)
            return;
        _peekedBottom = round.PeekBottomCard();
        Render();
    }

    private void AttemptSwap()
    {
        if (_paused || _shift?.CurrentRound is not { Phase: RoundPhase.ClientTurns } round || _timing is null)
            return;
        var snapshot = round.Snapshot();
        int seat = snapshot.ActiveSeat!.Value;
        QuietWindow window = _timing.WindowFor(_swapRepetitions++, extended: false, gloves: false);
        if (window.Contains(_swapCursor))
        {
            round.ActWithBottomCard(seat);
            _luck?.RecordDealerMinigame(success: true);
            _peekedBottom = null;
        }
        else
        {
            _luck?.RecordDealerMinigame(success: false);
            _exposedThisRound = true;
            AddCause(_risk!.Apply("failed-swap", $"swap-{_shift.CompletedRounds}-{_swapRepetitions}"));
        }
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
        var shift = _shift;
        var round = shift?.CurrentRound?.Snapshot();
        string tableName = shift is null || _playlist.Length == 0
            ? "Стіл блекджеку"
            : ShiftGamePlaylist.DisplayName(_playlist[Math.Min(shift.CompletedRounds, _playlist.Length - 1)]);
        _heading.Text = _paused ? "Пауза" : shift switch
        {
            null => "The House Always Wins",
            { Finished: true, MetTarget: true } => "План зміни виконано",
            { Finished: true } => "План зміни не виконано",
            { CurrentRound: null } => $"Початок зміни · {tableName}",
            _ => $"Стіл: {tableName}"
        };
        string luckText = _luck is null ? "" :
            $"    Удача круп'є {_luck.DealerLuck}/100 (серія x{_luck.Multiplier})" +
            string.Concat(_luck.GuestLuck.Select((luck, seat) => $" · Гість {seat + 1} {luck}/100"));
        _progress.Text = shift is null ? "Одна зміна за столами казино." :
            $"Раунди {shift.CompletedRounds}/{shift.Settings.RoundLimit}    Прибуток {shift.Profit:0.###}/{shift.Settings.ProfitTarget:0.###}    Гаманець {_ledger.Balance:0.##}" +
            $"\n{RiskSummary.FromService(_risk!).Headline} · {RiskAlertEvaluator.Evaluate(_risk!, _alerts!).StatusText}{luckText}" +
            (_peekedBottom is null ? "" : $"\nНижня карта: {Rank(_peekedBottom.Rank)}{Suit(_peekedBottom.Suit)}");
        _cards.Text = round is null ? (shift is null ? "" : $"Брифінг зміни: ціль прибутку {shift.Settings.ProfitTarget:0.##}, раундів {shift.Settings.RoundLimit}.") : Describe(round);
        string ledgerSummary = _report is null ? "" : $"\nЗароблено за зміну: +{_report.Earned:0.##} (баланс {_report.ClosingWallet:0.##})";
        _result.Text = shift is null || _lastResult is null ? _cause + ledgerSummary :
            string.Join("\n", _lastResult.Payouts.Select(payout => $"Гість {payout.Seat + 1} отримав {payout.Returned:0.###}")) +
            $"\nПрибуток раунду {_lastResult.CasinoProfit:0.###}{ledgerSummary}\n{_cause}";

        _advance.Text = shift is null ? "Нова зміна" : shift.Finished ? "До меню" : round?.Phase switch
        {
            RoundPhase.BetsClosed => "Роздати карти",
            RoundPhase.ClientTurns => $"Хід гостя {round.ActiveSeat + 1}",
            RoundPhase.DealerTurn => "Хід дилера",
            RoundPhase.Settlements => "Підбити підсумок",
            _ => "Наступний раунд"
        };
        _advance.Disabled = _paused;
        _peek.Visible = shift is { Finished: false } && round?.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = shift is { Finished: false } && round?.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _pause.Visible = shift is { Finished: false };
        _pause.Text = _paused ? "Продовжити" : "Пауза";
    }

    private static string Describe(RoundSnapshot round)
    {
        string dealer = Cards(round.DealerCards) + (round.DealerCardHidden ? " [прихована]" : "");
        if (round.DealerTotal is int dealerTotal)
            dealer += $" ({dealerTotal})";

        return $"Дилер: {dealer}\n" + string.Join("\n", round.Seats.Select(seat =>
            $"Гість {seat.Seat + 1}, ставка {seat.Stake:0.##}: {Cards(seat.Cards)}" +
            (seat.Cards.Count > 0 ? $" ({seat.Total})" : "")));
    }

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
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"))
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
