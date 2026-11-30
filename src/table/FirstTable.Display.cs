using Godot;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Screens;

namespace House.Table;

public partial class FirstTable
{
    private void Render()
    {
        string tableName = ShiftGamePlaylist.DisplayName(_activeGame);
        _heading.Text = TableHeading(tableName);
        RoundSnapshot? blackjack = _roundActive && _activeGame == CasinoGameType.Blackjack
            ? _bjRound?.Snapshot() : null;

        if (_shiftStarted && _risk is not null && _luck is not null)
        {
            _tableHud.ShowValues(_completedRounds, _roundLimit, _shiftProfit, _profitTarget, _ledger.Balance,
                _luck.DealerLuck, _luck.Multiplier, CurrentRoundLuck());
            RiskAlertSnapshot alert = RiskAlertEvaluator.Evaluate(_risk, _alerts!);
            _bossGauge.Update(_risk.Boss, _risk.Maximum, alert.BossLevel);
            _crowdGauge.Update(_risk.Crowd, _risk.Maximum, alert.CrowdLevel);

            UpdateSeats(blackjack, _luck, alert.CrowdLevel);
            UpdatePlayArea(blackjack);
            UpdateBriefing(tableName);
            UpdateTableHelp(blackjack);
            UpdateNotice(blackjack);
        }

        UpdateButtons(blackjack);
    }

    private string TableHeading(string tableName)
    {
        if (_paused)
            return "Пауза · таймери та анімації зупинено";
        if (!_shiftStarted)
            return "The House Always Wins";
        if (IsTraining)
            return _shiftFinished ? "Навчальну зміну завершено" : $"Навчальна зміна · {tableName}";

        string shift = $"Зміна {_shiftIndex + 1}/{_progression!.Shifts.Length}";
        if (_shiftFinished)
            return $"{shift} · Підсумок";
        return PracticeTableMode is not null ? $"Проба · {tableName}" : $"{shift} · {_shiftName} · {tableName}";
    }

    private void UpdateSeats(RoundSnapshot? blackjack, LuckState luck, RiskAlertLevel crowdLevel)
    {
        RiskAlertLevel mood = _exposedThisRound ? RiskAlertLevel.Danger : crowdLevel;
        bool showBets = _roundActive && (_activeGame != CasinoGameType.Blackjack || blackjack is not null);
        Vector2 extraLine = showBets ? new Vector2(0, 12) : Vector2.Zero;
        for (int seat = 0; seat < _portraits.Length; seat++)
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
            _seatPlates[seat].Size = layout.PlateSize + extraLine;
            _seatLabels[seat].Size = layout.LabelSize + extraLine;
            _chipStacks[seat].Position = layout.Chips + offset;

            bool activeSeat = blackjack?.ActiveSeat == seat;
            var plateStyle = NoirTheme.PanelStyle(new Color(activeSeat ? "261e12f0" : "12101ae8"), 0);
            plateStyle.BorderColor = activeSeat ? new Color("f4c553") : new Color("6b5630cc");
            plateStyle.BorderWidthBottom = activeSeat ? 3 : 1;
            _seatPlates[seat].AddThemeStyleboxOverride("panel", plateStyle);
            var (chips, description) = SeatBet(seat, blackjack);
            _chipStacks[seat].SetCount(chips);
            _seatLabels[seat].Text = $"{GuestLabel(seat)} · Удача {luck.LuckOfGuest(seat)}/100{description}";
        }
    }

    private (int Chips, string Description) SeatBet(int seat, RoundSnapshot? blackjack)
    {
        if (!_roundActive)
            return (0, "");

        static int Chips(decimal stake) => Math.Clamp((int)(stake / 3m), 1, 10);
        if (blackjack is not null && seat < blackjack.Seats.Count)
        {
            SeatSnapshot hand = blackjack.Seats[seat];
            string total = hand.Cards.Count > 0 ? $" · {hand.Total} очок" : "";
            return (Chips(hand.Stake), $"\nСтавка {hand.Stake:0.##}{total}");
        }
        if (_activeGame == CasinoGameType.Roulette && seat < _rouletteSeatBets.Count)
        {
            var bet = _rouletteSeatBets[seat].Bet;
            return (Chips(bet.Stake), $"\n{FormatRouletteBet(bet)}");
        }
        if (_activeGame == CasinoGameType.Dice && seat < _diceSeatBets.Count)
        {
            var bet = _diceSeatBets[seat].Bet;
            string type = bet.DoubleBet ? "Дубль (пара ×4)" : "Прохід (7, 11 ×2)";
            return (Chips(bet.Stake), $"\n{type} · ставка {bet.Stake}");
        }
        return (0, "");
    }

    private void UpdatePlayArea(RoundSnapshot? blackjack)
    {
        bool showBj = blackjack is not null;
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

        if (blackjack is not null)
        {
            SyncVisualCards(blackjack);
            _dealerTotalBadge.Text = blackjack.DealerTotal is int dt ? $"Рука дилера: {dt}"
                : blackjack.DealerCards.Count > 0 ? "Рука дилера (1 карта прихована)"
                : ShowGuidance ? "Ставки прийнято. Роздайте карти." : "Ставки прийнято";
        }
    }

    private void UpdateBriefing(string tableName)
    {
        _briefingPanel.Visible = !_roundActive || _shiftFinished;
        if (_shiftFinished && _report is not null)
            _briefingPanel.ShowResult(_shiftName, _shiftProfit, _profitTarget, _report);
        else if (!_roundActive)
            _briefingPanel.ShowBriefing(_shiftName, _profitTarget, _roundLimit, tableName, IsTraining);
    }

    private void UpdateNotice(RoundSnapshot? blackjack)
    {
        bool showWheel = _roundActive && _activeGame == CasinoGameType.Roulette;
        bool showDice = _roundActive && _activeGame == CasinoGameType.Dice;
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
                : blackjack?.Phase is (RoundPhase.BetsClosed or RoundPhase.ClientTurns) ? "Трюк відкриває випадкову вправу."
                : showDice ? "Можна кинути одразу або підготувати відскок."
                : showWheel ? "Можна крутити одразу або підготувати магніт."
                : "Пробіл — дія раунду. Esc — пауза.";
        }
        _noticePanel.Visible = showResult || !string.IsNullOrEmpty(_toastLabel.Text);
    }

    private string AdvanceText(RoundSnapshot? blackjack)
    {
        if (!_shiftStarted)
            return "Почати зміну";
        if (_shiftFinished)
            return HasNextShift ? $"Наступна зміна ({_shiftIndex + 2}/{_progression!.Shifts.Length})" : "Завершити і в меню";
        if (IsTraining && !_roundActive && _completedRounds == 0)
            return "Почати навчальну зміну";
        if (!_roundActive || _roundSettled)
            return $"Наступний раунд · {ShiftGamePlaylist.DisplayName(_playlist[_completedRounds])}";

        return _activeGame switch
        {
            CasinoGameType.Roulette => "Крутити колесо",
            CasinoGameType.Dice => "Кинути без трюку",
            CasinoGameType.Blackjack => blackjack?.Phase switch
            {
                RoundPhase.BetsClosed => "Роздати карти",
                RoundPhase.ClientTurns => $"Зіграти хід гостя · {GuestLabel(blackjack.ActiveSeat!.Value)}",
                RoundPhase.DealerTurn => "Зіграти хід круп'є",
                RoundPhase.Settlements => "Підбити підсумок",
                _ => "Далі"
            },
            _ => "Далі"
        };
    }

    private void UpdateButtons(RoundSnapshot? blackjack)
    {
        bool activeUnsettled = _shiftStarted && !_shiftFinished && _roundActive && !_roundSettled;
        bool isBj = activeUnsettled && _activeGame == CasinoGameType.Blackjack && blackjack is not null;
        bool isRoulette = activeUnsettled && _activeGame == CasinoGameType.Roulette;
        bool isDice = activeUnsettled && _activeGame == CasinoGameType.Dice;

        _advance.Text = AdvanceText(blackjack);
        _advance.Disabled = _paused;
        _advance.Icon = isDice ? _diceActionIcon : null;
        _peek.Visible = isBj && blackjack!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = isBj && blackjack!.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _reorderBtn.Visible = isBj && blackjack!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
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
}
