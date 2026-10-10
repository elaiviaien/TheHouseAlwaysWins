using System.Text.Json;
using Godot;
using House.Clients;
using House.Core;
using House.Risk;

namespace House.Table;

public partial class FirstTable : PanelContainer
{
    [Export] public int Seed { get; set; } = 19;

    private Label _heading = null!;
    private Label _progress = null!;
    private Label _cards = null!;
    private Label _result = null!;
    private Button _advance = null!;
    private Button _pause = null!;
    private BlackjackShift? _shift;
    private RiskService? _risk;
    private RegularClient? _guest;
    private IRandom? _bets;
    private RoundResult? _lastResult;
    private string _cause = "";
    private bool _paused;

    public override void _Ready()
    {
        _heading = GetNode<Label>("Content/Heading");
        _progress = GetNode<Label>("Content/Progress");
        _cards = GetNode<Label>("Content/Cards");
        _result = GetNode<Label>("Content/Result");
        _advance = GetNode<Button>("Content/Actions/Advance");
        _pause = GetNode<Button>("Content/Actions/Pause");
        _advance.Pressed += Advance;
        _pause.Pressed += TogglePause;
        Render();
        _advance.GrabFocus();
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
            _shift = new BlackjackShift(Read<ShiftSettings>("core/config/first-shift.json"), new SeededRandom(Seed));
            _guest = new RegularClient(Read<GuestSettings>("clients/config/regular-guest.json"));
            _risk = new RiskService(Read<RiskSettings>("risk/config/first-shift.json"));
            _bets = new SeededRandom(~Seed);
        }
        else if (_shift.Finished)
        {
            _shift = null;
        }
        else if (_shift.CurrentRound is null or { Phase: RoundPhase.Reaction })
        {
            var round = _shift.StartRound();
            for (int seat = 0; seat < _shift.Settings.GuestCount; seat++)
                round.PlaceBet(seat, _guest!.ChooseStake(_bets!));
            round.CloseBets();
            _lastResult = null;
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
                    round.Act(seat, _guest!.Decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
                    break;
                case RoundPhase.DealerTurn:
                    round.StepDealer();
                    break;
                case RoundPhase.Settlements:
                    _lastResult = _shift.FinishRound();
                    if (_lastResult.CasinoProfit < 0)
                        AddCause(_risk!.Apply("round-loss", $"round-{_lastResult.Number}"));
                    if (_shift.Finished && !_shift.MetTarget)
                        AddCause(_risk!.Apply("missed-target", "shift-end"));
                    break;
            }
        }
        Render();
    }

    private void AddCause(RiskChange? change)
    {
        if (change is not null)
            _cause = string.IsNullOrEmpty(_cause) ? change.Cause : $"{_cause}\n{change.Cause}";
    }

    private void Render()
    {
        var shift = _shift;
        var round = shift?.CurrentRound?.Snapshot();
        _heading.Text = _paused ? "Пауза" : shift switch
        {
            null => "The House Always Wins",
            { Finished: true, MetTarget: true } => "План зміни виконано",
            { Finished: true } => "План зміни не виконано",
            { CurrentRound: null } => "Початок зміни",
            _ => "Стіл блекджеку"
        };
        _progress.Text = shift is null ? "Одна зміна за столом блекджеку." :
            $"Раунди {shift.CompletedRounds}/{shift.Settings.RoundLimit}    Прибуток {shift.Profit:0.###}/{shift.Settings.ProfitTarget:0.###}" +
            $"\nГнів {_risk!.Boss}/{_risk.Maximum}    Підозра {_risk.Crowd}/{_risk.Maximum}";
        _cards.Text = round is null ? "" : Describe(round);
        _result.Text = shift is null || _lastResult is null ? "" :
            string.Join("\n", _lastResult.Payouts.Select(payout => $"Гість {payout.Seat + 1} отримав {payout.Returned:0.###}")) +
            $"\nПрибуток раунду {_lastResult.CasinoProfit:0.###}\n{_cause}";

        _advance.Text = shift is null ? "Нова зміна" : shift.Finished ? "До меню" : round?.Phase switch
        {
            RoundPhase.BetsClosed => "Роздати карти",
            RoundPhase.ClientTurns => $"Хід гостя {round.ActiveSeat + 1}",
            RoundPhase.DealerTurn => "Хід дилера",
            RoundPhase.Settlements => "Підбити підсумок",
            _ => "Наступний раунд"
        };
        _advance.Disabled = _paused;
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
