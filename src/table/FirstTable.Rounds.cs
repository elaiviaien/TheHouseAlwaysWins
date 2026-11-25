using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable
{
    private void StartNextRound()
    {
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        // Після завантаження ті самі раунди мають давати ті самі ставки й результати.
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
}
