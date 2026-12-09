using Godot;
using House.Core;
using House.Core.Modes;
using House.Screens;

namespace House.Table;

public partial class FirstTable
{
    private const int MagnetRadius = 2;
    private Panel _tableHelp = null!;
    private Label _helpTitle = null!;
    private Label _helpRules = null!;
    private Label _helpAction = null!;
    private Card? _knownTopCard;

    private void BuildTableHelp()
    {
        _tableHelp = new Panel { Name = "TableHelp", MouseFilter = MouseFilterEnum.Ignore };
        _tableHelp.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af5"), 12));
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 6);
        _helpTitle = NoirTheme.Heading("", 18);
        _helpRules = NoirTheme.Body("", 15, NoirTheme.Cream);
        _helpAction = NoirTheme.Body("", 15, NoirTheme.Gold);
        content.AddChild(_helpTitle);
        content.AddChild(_helpRules);
        content.AddChild(_helpAction);
        _tableHelp.AddChild(content);
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        content.OffsetLeft = content.OffsetTop = 12;
        content.OffsetRight = content.OffsetBottom = -12;
        _stage.AddChild(_tableHelp);
    }

    private void UpdateTableHelp(RoundSnapshot? blackjack)
    {
        bool visible = ShowGuidance && _roundActive && !_shiftFinished;
        _tableHelp.Visible = visible;
        if (!visible)
            return;

        bool cards = _activeGame == CasinoGameType.Blackjack;
        _tableHelp.Position = cards ? new Vector2(866, 420) : new Vector2(28, 324);
        _tableHelp.Size = cards ? new Vector2(386, 194) : new Vector2(362, 266);
        switch (_activeGame)
        {
            case CasinoGameType.Blackjack when blackjack is not null:
                _helpTitle.Text = "Блекджек · мета руки";
                _helpRules.Text = "Ближче до 21 виграє. Перебір гостя залишає ставку казино. Круп'є стоїть на 17 і вище.";
                _helpAction.Text = BlackjackHelp(blackjack);
                break;
            case CasinoGameType.Dice:
                _helpTitle.Text = "Кості · суть гри за казино";
                _helpRules.Text = "Ви хочете, щоб ставки гостей програли. Прохід: казино бере ставку на 2, 3, 12; платить ×2 на 7, 11; решта — повернення. Дубль: різні грані — казино бере ставку; пара — виплата ×4.";
                _helpAction.Text = _roundSettled ? "У «Деталях» видно виплату кожному гостю."
                    : DiceHelp();
                break;
            case CasinoGameType.Roulette:
                _helpTitle.Text = "Рулетка · ставки гостей";
                _helpRules.Text = "Ставки видно під портретами. Виплата залежить від числа, кольору, парності або діапазону. На 0 виграє лише ставка на 0. Прибуток казино = ставки мінус виплати.";
                _helpAction.Text = _roundSettled ? "У «Деталях» видно, чиї ставки зіграли."
                    : RouletteHelp();
                break;
        }

    }

    private string BlackjackHelp(RoundSnapshot round)
    {
        if (_roundSettled)
            return "У «Деталях» видно виплати за руки.";
        if (round.Phase == RoundPhase.BetsClosed)
            return "Роздайте карти. Оцінювати, кому зашкодить нижня карта, зручніше після роздачі.";
        if (round.ActiveSeat is not int seat)
            return round.Phase == RoundPhase.DealerTurn
                ? "Зіграйте хід круп'є. Якщо він перебере, гості без перебору виграють."
                : "Підбийте підсумок, щоб побачити виплати й прибуток.";

        SeatSnapshot guest = round.Seats[seat];
        bool willDraw = _guests[seat].Decide(guest, round.DealerCards[0]) == ClientAction.Hit;
        string current = $"{GuestLabel(seat)} · {guest.Total} очок. ";
        if (_knownTopCard is { } top && _bjRound?.IsCardInDeck(top) == true && willDraw)
        {
            Hand withTop = WithCard(guest, top);
            return current + $"Звичайний хід видасть перекладену карту: {withTop.Total} очок"
                + (withTop.IsBust ? " і перебір." : ".");
        }
        if (_peekedBottom is not { } bottom)
            return current + (willDraw
                ? "Гість добиратиме. Підгляньте нижню карту й перевірте, чи вона дасть перебір."
                : "Гість зупиниться. Підгляньте низ колоди й оцініть, чи примусова підміна дасть перебір.");

        Hand withBottom = WithCard(guest, bottom);
        if (!withBottom.IsBust)
            return current + $"З нижньою картою буде {withBottom.Total} очок, без перебору. Зіграйте звичайний хід.";
        return current + (willDraw
            ? $"Нижня карта дасть {withBottom.Total}: перебір. Перекладіть її нагору й зіграйте хід або застосуйте «Підміну»."
            : $"Нижня карта дасть {withBottom.Total}: перебір. Звичайний хід зупинить гостя, а «Підміна» видасть йому карту.");
    }

    private static Hand WithCard(SeatSnapshot guest, Card extra)
    {
        var hand = new Hand();
        foreach (Card card in guest.Cards)
            hand.Add(card);
        hand.Add(extra);
        return hand;
    }

    private string DiceHelp()
    {
        if (_diceQualified)
            return $"Грань {_dieOrientation.Top} на першому кубику стане імовірнішою. Другий кубик випадковий. Утримуйте кнопку відскоку й відпустіть у зеленій зоні.";

        var bets = _diceSeatBets.Select(entry => entry.Bet).ToArray();
        if (bets.All(bet => bet.DoubleBet))
            return "Другий кубик випадковий, тож бортик не змінить шансу «Дубля». Кидайте без трюку.";

        decimal regular = DiceTableOdds.ExpectedProfit(bets, FairDieWeights);
        decimal[] rimProfit = DiceRimFaces.Select(face =>
            DiceTableOdds.ExpectedProfit(bets, _dicePlanner!.Preview(face, 100).FaceWeights)).ToArray();
        int best = Array.IndexOf(rimProfit, rimProfit.Max());
        string purpose = "Оберіть бортик і звірте шанси праворуч.";
        if (rimProfit[best] <= regular)
            return $"{purpose} За цих ставок краще кинути без трюку.";

        string bestRim = DiceRimNames[best];
        string next = best == _selectedRim ? "Підготуйте відскок." : "Перемкніться на нього.";
        return $"{purpose} За цих ставок вигідніший {bestRim} бортик (грань {DiceRimFaces[best].Top}). {next}";
    }

    private static int FindRecommendedPocket(IReadOnlyList<RouletteBet> bets)
    {
        int[] payouts = Enumerable.Range(0, RouletteGame.Wheel.Count)
            .Select(number => bets.Sum(bet => RouletteGame.ReturnFor(bet, number))).ToArray();
        return Enumerable.Range(0, RouletteGame.Wheel.Count).MinBy(index =>
            RouletteInfluencePlanner.TargetPockets(RouletteGame.Wheel[index], MagnetRadius).Sum(pocket => payouts[pocket]));
    }

    private string RouletteHelp()
    {
        int number = RouletteGame.Wheel[_selectedPocketIndex];
        int[] pockets = RouletteInfluencePlanner.TargetPockets(number, MagnetRadius);
        string target = $"Сектор магніту {number}: {string.Join(", ", pockets)}.";
        if (_magnetQualified)
            return $"{target} Тримайте магніт лише в золотій дузі.";

        int recommended = RouletteGame.Wheel[_recommendedPocketIndex];
        string advice = number == recommended ? "Цей сектор дає найменші середні виплати."
            : $"Найменші середні виплати в секторі {recommended}.";
        return $"{target} {advice}\nКлацніть число на ободі, щоб змінити ціль.";
    }
}
