using Godot;
using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable
{
    private RoundLuckRules _roundLuckRules = null!;
    private RoundLuck _roundLuck;
    private bool _rewardedTrickThisRound;
    private string _roundLuckNote = "";
    private string _lastLuckChange = "";
    private Button _luckHelpButton = null!;
    private AcceptDialog _luckHelpDialog = null!;

    private void LoadRoundLuckRules()
    {
        _roundLuckRules = Read<RoundLuckRules>("table/config/round-luck.json");
        _roundLuckRules.Validate();
        _luckGames = _luckGames! with
        {
            SlotJackpotDelta = _roundLuckRules.SlotJackpotDelta,
            SlotPairDelta = _roundLuckRules.SlotPairDelta,
            SlotMissPenalty = _roundLuckRules.SlotMissPenalty,
            CoinFlipWinDelta = _roundLuckRules.CoinWinDelta,
            CoinFlipLossPenalty = _roundLuckRules.CoinLossPenalty
        };
    }

    private LuckConfig TableLuckConfig() => Read<LuckConfig>("clients/config/luck.json") with
    {
        MinigameDealerLuckGain = _roundLuckRules.QuietTrickGain,
        MinigameClientLuckDrain = 0,
        StreakBonusPerStep = 0
    };

    private void BuildLuckHelp()
    {
        _luckHelpDialog = CreateHelpDialog("Як працює удача");
        _luckHelpButton = BindTrickButton("%LuckHelp", OpenLuckHelp);
    }

    private void OpenLuckHelp()
    {
        if (_luck is null || _interlude is not null)
            return;

        RoundLuck luck = CurrentRoundLuck();
        string edge = luck.Advantage > 0 ? "круп'є" : "гостей";
        string numbers = $"Круп'є {_luck.DealerLuck}/100 · гості в середньому {_luck.ClientLuck}/100.";
        string rule = luck.Chance == 0 ? "Удача сторін однакова."
            : $"Перевага {edge}. Шанс її впливу на {(_roundActive && !_roundSettled ? "цей" : "наступний")} раунд: {luck.Chance}%.";
        bool resume = !_paused && !_shiftFinished;
        if (resume)
            TogglePause();
        _luckHelpDialog.DialogText = $"{numbers}\n{rule}\n\n" +
            "На початку раунду гра порівнює удачу сторін. Якщо перевага спрацьовує, у блекджеку вона підбирає початкову роздачу. " +
            "У рулетці й костях вона впливає на звичайний спін або кидок. Магніт і вдалий відскок задають власний результат.\n\n" +
            $"Шанс впливу має ліміт {_roundLuckRules.MaximumInfluencePercent}%. Це шанс отримати кращий варіант для своєї сторони. " +
            "Прибуток зміни рахують окремо, за фактичними виплатами всіх раундів.\n\n" +
            $"Перший тихий трюк у раунді додає до {_roundLuckRules.QuietTrickGain} удачі круп'є. " +
            "Серія × збільшує чайові. Автомат змінює вашу удачу, монетка змінює удачу обраного гостя." +
            (string.IsNullOrEmpty(_lastLuckChange) ? "" : $"\n\nОстання зміна: {_lastLuckChange}");
        if (resume)
        {
            _luckHelpDialog.VisibilityChanged += ResumeWhenHidden;
            void ResumeWhenHidden()
            {
                if (_luckHelpDialog.Visible)
                    return;
                _luckHelpDialog.VisibilityChanged -= ResumeWhenHidden;
                if (_paused)
                    TogglePause();
            }
        }
        _luckHelpDialog.PopupCentered(new Vector2I(670, 440));
    }

    private RoundLuck CurrentRoundLuck() =>
        _roundActive && !_roundSettled ? _roundLuck : RoundLuck.From(_luck!, _roundLuckRules);

    private void CaptureRoundLuck()
    {
        _roundLuck = RoundLuck.From(_luck!, _roundLuckRules);
        _rewardedTrickThisRound = false;
        _roundLuckNote = _roundLuck.Chance == 0 ? "Удача рівна. Раунд зіграно зі звичайною випадковістю."
            : $"Шанс впливу удачі {_roundLuck.Chance}%. Цього раунду перевага не спрацювала.";
    }

    private ClientAction DecideBlackjack(SeatSnapshot seat, Card dealerCard) =>
        _guests[seat.Seat].Decide(seat, dealerCard);

    private BlackjackRound PrepareBlackjack()
    {
        decimal[] stakes = _guests.Select(guest => guest.ChooseStake(_bets)).ToArray();
        if (!_roundLuck.RollsInfluence(_rng))
            return RoundLuck.DealPlan(_rng, stakes);

        int seed = PickLuckyResult(() => _rng.NextInt(int.MaxValue),
            candidate => RoundLuck.ForecastBlackjack(new SeededRandom(candidate), stakes, DecideBlackjack),
            "прогноз роздачі");
        return RoundLuck.DealPlan(new SeededRandom(seed), stakes);
    }

    private T PickLuckyResult<T>(Func<T> draw, Func<T, decimal> houseProfit, string stage)
    {
        (T result, bool changed) = _roundLuck.Select(_roundLuckRules.CandidateCount, draw, houseProfit);
        string side = _roundLuck.Advantage > 0 ? "круп'є" : "гостей";
        _roundLuckNote = $"Удача {side} спрацювала ({_roundLuck.Chance}%). " +
            (changed ? $"Обрано вигідніший {stage}." : "Перший варіант уже був найвигіднішим для цієї сторони.");
        return result;
    }

    private void UseTrickResult(string usedTrick)
    {
        _roundLuckNote = $"{usedTrick} визначив шанси цього раунду. Перевага удачі діє на звичайний хід.";
    }

    private (int First, int Second) RollDiceWithLuck()
    {
        (int First, int Second) Draw() => (_rng.NextInt(6) + 1, _rng.NextInt(6) + 1);
        if (!_roundLuck.RollsInfluence(_rng))
            return Draw();

        return PickLuckyResult(Draw, roll => _diceSeatBets.Sum(entry =>
            entry.Bet.Stake - DiceTableOdds.Returned(entry.Bet, roll.First, roll.Second)), "кидок");
    }

    private void RecordQuietTrick()
    {
        if (_rewardedTrickThisRound || _luck is null)
            return;
        _rewardedTrickThisRound = true;
        int before = _luck.DealerLuck;
        _luck.RecordDealerMinigame(success: true);
        int added = _luck.DealerLuck - before;
        _lastLuckChange = added > 0 ? $"Тихий трюк: удача круп'є +{added}." : "Удача круп'є вже на максимумі.";
        _cause = string.IsNullOrEmpty(_cause) ? _lastLuckChange : $"{_cause} {_lastLuckChange}";
    }
}
