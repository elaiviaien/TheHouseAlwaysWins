using Godot;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Screens.Logic;
using House.Table;
using House.Table.Logic;

namespace House.Screens;

public partial class GameRoot
{
    private async Task CheckPlaytestGuidance()
    {
        string? saveBeforeTraining = File.Exists(_checkpointPath) ? File.ReadAllText(_checkpointPath) : null;
        ShowMainMenu();
        ButtonControl(_screenHost.GetChild<Control>(0), "Навчання").EmitSignal(Button.SignalName.Pressed);
        var training = _screenHost.GetChild<FirstTable>(0);
        if (!training.IsTraining || training.PracticeTableMode is not null)
            throw new InvalidOperationException("Training must open a full shift at the table.");
        bool triedToSave = false;
        training.CheckpointSaved += _ => triedToSave = true;

        int trainingRounds = ReadJson<ShiftProgressionConfig>("res://src/core/config/shifts.json").Shifts[0].RoundLimit;
        for (int index = 0; index < trainingRounds; index++)
        {
            training.Advance();
            var (mode, rule) = (index % 3) switch
            {
                0 => (CasinoGameType.Blackjack, "Ближче до 21"),
                1 => (CasinoGameType.Roulette, "На 0 виграє лише ставка на 0"),
                _ => (CasinoGameType.Dice, "Прохід: казино бере ставку")
            };
            if (mode == CasinoGameType.Blackjack)
                training.Advance();

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var help = (Control)training.FindChild("TableHelp", owned: false);
            var notice = (Control)training.FindChild("TableNotice", owned: false);
            if (training.ActiveGame != mode || !help.IsVisibleInTree() || !HasText(help, label => label.Contains(rule)))
                throw new InvalidOperationException($"The training shift did not show its {mode} rule.");
            if (help.GetGlobalRect().End.Y > notice.GetGlobalRect().Position.Y)
                throw new InvalidOperationException($"The {mode} training help overlaps the notice.");
            if (index == 0)
                await CheckGuidedBlackjack(training, help);
            FinishRoundInTest(training, index);
        }

        if (!training.IsShiftFinished || !HasText(training, text => text == "Навчальну зміну завершено"))
            throw new InvalidOperationException("Training did not end after one complete shift.");
        ButtonControl(training, "Завершити і в меню").EmitSignal(Button.SignalName.Pressed);
        string? saveAfterTraining = File.Exists(_checkpointPath) ? File.ReadAllText(_checkpointPath) : null;
        if (_screenHost.GetChild(0) is not MainMenuScreen || triedToSave || saveAfterTraining != saveBeforeTraining)
            throw new InvalidOperationException("Training must return to the menu and preserve the campaign checkpoint.");
        GD.Print("SMOKE: PASS Training plays a full guided shift across all three tables without saving");

        await CheckNormalShiftUsesNoGuidance(trainingRounds);
        ShowGuide();
        ButtonControl(_screenHost.GetChild<Control>(0), "Докладні правила").EmitSignal(Button.SignalName.Pressed);
        if (_screenHost.GetChild(0) is not TutorialScreen)
            throw new InvalidOperationException("The detailed rules are no longer available from the guide.");


        var config = ReadJson<ShiftProgressionConfig>("res://src/core/config/shifts.json");
        string[] catalog = ReadJson<MinigameCatalogEntry[]>("res://src/screens/config/minigames.json")
            .Where(entry => entry.Id is not ("cards" or "wheel" or "dice")).Select(entry => entry.Id).ToArray();
        var seen = new HashSet<string>();
        for (int index = 0; index < catalog.Length; index++)
        {
            int shift = index < config.Shifts[0].RoundLimit ? 0 : 1;
            int rounds = shift == 0 ? index : index - config.Shifts[0].RoundLimit;
            var checkpoint = new ShiftCheckpoint(shift, 19, rounds, 0, 0, 50, 50, 0, 0);
            FirstTable table = ShowTable(checkpoint, null, saveProgress: false);
            TableExercise exercise = table.RoundExercise;
            if (!seen.Add(exercise.Id))
                throw new InvalidOperationException($"Exercise {exercise.Id} repeated before the pool was exhausted.");
            ButtonControl(table, $"Вправа: {exercise.Title}").EmitSignal(Button.SignalName.Pressed);
            Control overlay = table.GetNode<Control>("ShiftInterlude");
            ButtonControl(overlay, "До столу").EmitSignal(Button.SignalName.Pressed);
            if (table.HasNode("ShiftInterlude") || table.CompletedRounds != rounds ||
                !HasText(table, text => text == "50/100  ×1"))
                throw new InvalidOperationException("Practice changed the round or luck.");
        }
        if (!seen.SetEquals(catalog))
            throw new InvalidOperationException("The shift rotation is missing a playable catalog exercise.");
        GD.Print("SMOKE: PASS All catalog exercises rotate in shifts without repeats or campaign progress");

        FirstTable nextRound = ShowTable(null, null, saveProgress: false);
        string firstExercise = nextRound.RoundExercise.Id;
        PlayFirstRound(nextRound);
        if (nextRound.RoundExercise.Id == firstExercise ||
            !ButtonControl(nextRound, $"Вправа: {nextRound.RoundExercise.Title}").IsVisibleInTree())
            throw new InvalidOperationException("Finishing a round did not show the next exercise.");
    }

    private async Task CheckNormalShiftUsesNoGuidance(int rounds)
    {
        string campaignPath = _checkpointPath;
        string verificationPath = Path.Combine(Path.GetDirectoryName(campaignPath)!, $"normal-shift-{Guid.NewGuid():N}.json");
        _checkpointPath = verificationPath;
        try
        {
            ShowMainMenu();
            ButtonControl(_screenHost.GetChild<Control>(0), "Нова зміна").EmitSignal(Button.SignalName.Pressed);
            var regular = _screenHost.GetChild<FirstTable>(0);
            if (regular.IsTraining || regular.PracticeTableMode is not null)
                throw new InvalidOperationException("New shift did not open ordinary play.");
            var regularModes = new HashSet<CasinoGameType>();
            for (int index = 0; index < rounds; index++)
            {
                regular.Advance();
                regularModes.Add(regular.ActiveGame);
                var tableHelp = (Control)regular.FindChild("TableHelp", owned: false);
                var impact = (Control)regular.FindChild("TrickImpact", owned: false);
                var notice = (Control)regular.FindChild("TableNotice", owned: false);
                if (tableHelp.IsVisibleInTree() || impact.IsVisibleInTree() || notice.IsVisibleInTree() ||
                    Controls<Button>(regular).Any(button => button.IsVisibleInTree() && button.Text.StartsWith("До рекомендованого сектора")))
                    throw new InvalidOperationException("A normal shift showed unsolicited coaching.");
                if (regular.ActiveGame == CasinoGameType.Roulette)
                {
                    await QualifyMagnetInTest(regular);
                    if (!impact.IsVisibleInTree() || !HasText(impact, label => label.StartsWith("Заряд")) ||
                        HasText(impact, label => label.Contains("До 3/3:") || label.Contains("Тримайте магніт")))
                        throw new InvalidOperationException("A normal shift must retain live magnet data without coaching.");
                }
                FinishRoundInTest(regular, index);
            }
            if (regularModes.Count != 3 || !regular.IsShiftFinished || LoadCheckpoint() is null)
                throw new InvalidOperationException("The ordinary shift did not complete and save its three-table route.");
        }
        finally
        {
            _checkpointPath = campaignPath;
            if (File.Exists(verificationPath))
                File.Delete(verificationPath);
        }
        GD.Print("SMOKE: PASS New shift completes and saves with instrument readings and without hints");
    }

    private static void FinishRoundInTest(FirstTable table, int completed)
    {
        for (int step = 0; step < 35 && table.CompletedRounds == completed; step++)
            table.Advance();
        if (table.CompletedRounds != completed + 1)
            throw new InvalidOperationException("The round did not settle.");
    }

    private async Task CheckGuidedBlackjack(FirstTable practice, Control help)
    {
        if (!HasText(help, label => label.Contains("15 очок") && label.Contains("Гість добиратиме")))
            throw new InvalidOperationException("The lesson does not start with the promised vulnerable hand.");

        OpenTrickForTest(practice, "Підглянути", "micro-Memory");
        var peek = practice.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(peek);
        await ToSignal(GetTree().CreateTimer(peek.Challenge.ObserveSeconds + 0.1), SceneTreeTimer.SignalName.Timeout);
        foreach (int digit in peek.Challenge.Sequence)
            ButtonControl(peek, $"Цифра {digit + 1}").EmitSignal(Button.SignalName.Pressed);
        ButtonControl(peek, "Підтвердити код").EmitSignal(Button.SignalName.Pressed);
        ButtonControl(peek, "Підглянути").EmitSignal(Button.SignalName.Pressed);
        if (!HasText(help, label => label.Contains("25: перебір") && label.Contains("Перекладіть")))
            throw new InvalidOperationException("Peeking did not explain the actual card and recommend moving it.");

        OpenTrickForTest(practice, "Перекласти нагору", "micro-Track");
        var move = practice.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(move);
        var rules = move.Challenge.Rules;
        double trackTime = move.Challenge.ObserveSeconds + rules.TrackSwaps * rules.SwapSeconds;
        await ToSignal(GetTree().CreateTimer(trackTime + 0.1), SceneTreeTimer.SignalName.Timeout);
        ButtonControl(move, $"Позиція {move.Challenge.TrackedSlot + 1}").EmitSignal(Button.SignalName.Pressed);
        ButtonControl(move, "Перекласти карту").EmitSignal(Button.SignalName.Pressed);
        if (!HasText(help, label => label.Contains("перекладену карту: 25 очок")))
            throw new InvalidOperationException("The hint lost track of the known top card.");
        practice.Advance();
        if (!HasText(practice, label => label.Contains("25 очок") && !label.Contains("перекладену карту")))
            throw new InvalidOperationException("The normal draw did not produce the predicted bust.");
        GD.Print("SMOKE: PASS Guided blackjack predicts and produces the 15-to-25 bust");
    }

    private async Task CheckPolishedInputs()
    {
        FirstTable keyboardTable = ShowTable(null, CasinoGameType.Blackjack);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SendKey(Key.Space, true);
        SendKey(Key.Space, true, echo: true);
        SendKey(Key.Space, false);
        ButtonControl(keyboardTable, "Роздати карти");
        SendKey(Key.Space, true);
        SendKey(Key.Space, false);
        ButtonControl(keyboardTable, "Зіграти хід гостя · Марта");
        GD.Print("SMOKE: PASS Space advances exactly once per press");

        await CheckStaticGuestPortraits();
        CheckRandomTrickPool();
        await CheckStandaloneExercisesAsTricks();
        await CheckRoulettePocketSelection();
        await CheckLuckAtEachTable();

        FirstTable savedRisk = ShowTable(new ShiftCheckpoint(1, 19, 1, 0, 0, 50, 50, 54, 76), null, saveProgress: false);
        if (!HasText(savedRisk, text => text == "Гнів боса  54/100") ||
            !HasText(savedRisk, text => text == "Підозра гостей  76/100"))
            throw new InvalidOperationException("Continuing a shift changed the saved risk.");
        savedRisk.RestoreCheckpoint(new ShiftCheckpoint(1, 19, 0, 0, 0, 50, 50, 54, 76, StartsNewShift: true));
        if (!HasText(savedRisk, text => text == "Гнів боса  54/100") ||
            !HasText(savedRisk, text => text == "Підозра гостей  61/100"))
            throw new InvalidOperationException("The following shift did not apply exactly one crowd relief.");
        GD.Print("SMOKE: PASS risk survives restore and new-shift relief applies once");

        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task WaitUntil(Func<bool> condition, string message, ulong timeoutMs = 4000)
        {
            ulong deadline = Time.GetTicksMsec() + timeoutMs;
            while (!condition() && Time.GetTicksMsec() < deadline)
                await Frame();
            if (!condition())
                throw new InvalidOperationException(message);
        }

        LaunchFromCatalog("micro-Memory");
        var memory = _screenHost.GetChild<MicroChallengeOverlay>(0);
        StartExercise(memory);
        await WaitUntil(() => !memory.Challenge.Preview, "Memory never accepted input.");
        foreach (int digit in memory.Challenge.Sequence)
        {
            Key key = (Key)((int)Key.Key1 + digit);
            SendKey(key, true);
            SendKey(key, true, echo: true);
            SendKey(key, false);
        }
        if (!memory.Challenge.MemoryReady || memory.Result is not null)
            throw new InvalidOperationException("Fast input did not collect exactly four digits.");
        ButtonControl(memory, "Підтвердити код").EmitSignal(Button.SignalName.Pressed);
        if (memory.Result is not true)
            throw new InvalidOperationException("The four correct digits did not pass.");
        GD.Print("SMOKE: PASS rapid memory input records four digits before confirmation");

        LaunchFromCatalog("micro-Hold");
        Control hold = _screenHost.GetChild<Control>(0);
        await Frame();
        await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        if (!HasText(hold, text => text.Contains("Таймер почнеться")))
            throw new InvalidOperationException("The exercise started before Ready.");
        StartExercise(hold);
        ButtonControl(hold, "Утримувати рух").GrabFocus();
        SendKey(Key.Space, true);
        await WaitUntil(() => HasText(hold, label => label.StartsWith("Виконано руху:") && !label.EndsWith(" 0%")),
            "Holding Space did not advance the movement.");
        SendKey(Key.Space, false);
        await WaitUntil(() => HasText(hold, label => label.Contains("ось-ось повернеться")),
            "The guest did not warn before turning.");
        await WaitUntil(() => HasText(hold, label => label.Contains("Гість дивиться")),
            "The gaze prompt did not update without button input.");
        SendKey(Key.Escape, true);
        SendKey(Key.Escape, false);
        await WaitUntil(() => HasText(hold, label => label.StartsWith("Пауза")), "Escape did not pause the exercise.");
        GD.Print("SMOKE: PASS Hold input, progress, gaze warning and Escape");

        LaunchFromCatalog("coins");
        Control coins = _screenHost.GetChild<Control>(0);
        ButtonControl(coins, "Почати партію").EmitSignal(Button.SignalName.Pressed);
        await Frame();
        GetViewport().NotifyMouseEntered();
        var board = (Control)coins.FindChild("FlickBoard", owned: false);
        var config = ReadJson<CoinFlickConfig>("res://src/table/config/coin-flick.json");
        var game = new CoinFlick(config, new SeededRandom(41));
        FlickPoint first = game.Coins[0].Position;
        Vector2 configured = new((float)config.Width, (float)config.Height);
        float scale = Math.Min(board.Size.X / configured.X, board.Size.Y / configured.Y);
        Vector2 selection = board.GetGlobalTransformWithCanvas() *
            ((board.Size - configured * scale) / 2 + new Vector2((float)first.X, (float)first.Y) * scale);
        SendClick(selection, true);
        SendClick(selection, false);
        await Frame();
        if (!HasText(coins, label => label.EndsWith("Ваш хід")))
            throw new InvalidOperationException("A click without a drag launched a coin.");
        SendClick(selection, true);
        Vector2 release = selection - new Vector2(36, 12);
        MovePointer(release);
        SendClick(release, false);
        await WaitUntil(() => HasText(coins, label => label.EndsWith("Фішка рухається")), "Dragging and releasing did not launch the coin.");
        GD.Print("SMOKE: PASS Coin drag and release");

        LaunchFromCatalog("micro-Trace");
        Control trace = _screenHost.GetChild<Control>(0);
        await CompleteTrace((MicroChallengeOverlay)trace);
        GD.Print("SMOKE: PASS Trace drag completes all checkpoints");

        FirstTable blackjack = ShowTable(null, CasinoGameType.Blackjack);
        blackjack.Advance();
        blackjack.Advance();
        await Frame();
        var hands = blackjack.FindChildren("*", "Node2D", owned: false).OfType<DealerHandActor>().Single();
        Sprite2D[] sprites = hands.GetChildren().OfType<Sprite2D>().ToArray();
        if (sprites.Length != 2 || sprites.Any(sprite => !sprite.RegionEnabled || sprite.RegionRect.End.X > 1400))
            throw new InvalidOperationException("The dealer must show two cropped hands with no third pose.");
        var hand = hands.GetNode<Sprite2D>("DealingHand");
        CardView cardInFlight = Controls<CardView>(blackjack).First(card => card.Face is not null);
        blackjack.TogglePause();
        Vector2 pausedHand = hand.Position;
        Vector2 pausedCard = cardInFlight.Position;
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (pausedHand != hand.Position || pausedCard != cardInFlight.Position)
            throw new InvalidOperationException("The dealer hand or card moved while paused.");
        blackjack.TogglePause();
        await WaitUntil(() => pausedHand != hand.Position && pausedCard != cardInFlight.Position,
            "The dealer hand and dealt card did not resume together.");
        GD.Print("SMOKE: PASS Dealer hand and dealt card freeze and resume together");

        int cardsBeforeSwap = Controls<CardView>(blackjack).Count(card => card.Face is not null);
        var luckRules = ReadJson<LuckConfig>("res://src/clients/config/luck.json");
        var riskRules = ReadJson<RiskSettings>("res://src/risk/config/first-shift.json");
        string initialLuck = $"{luckRules.DefaultDealerLuck}/100  ×1";
        string initialSuspicion = $"Підозра гостей  0/{riskRules.Maximum}";
        ButtonControl(blackjack, "Підміна").EmitSignal(Button.SignalName.Pressed);
        var aborted = blackjack.GetNode<Control>("ShiftInterlude");
        blackjack.Advance();
        ButtonControl(aborted, "Відмовитися").EmitSignal(Button.SignalName.Pressed);
        if (Controls<CardView>(blackjack).Count(card => card.Face is not null) != cardsBeforeSwap ||
            !HasText(blackjack, text => text == initialLuck) || !HasText(blackjack, text => text == initialSuspicion))
            throw new InvalidOperationException("Canceling the exercise changed the cards, luck or suspicion.");

        OpenTrickForTest(blackjack, "Підміна", "micro-Hold");
        var missed = blackjack.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(missed);
        await WaitUntil(() => HasText(missed, text => text.Contains("Гість дивиться")),
            "The swap exercise did not reach an unsafe window.");
        ButtonControl(missed, "Утримувати рух").GrabFocus();
        SendKey(Key.Space, true);
        await WaitUntil(() => missed.Result is not null, "Holding under the guest's gaze did not fail the exercise.");
        SendKey(Key.Space, false);
        if (missed.Result is not false)
            throw new InvalidOperationException("Holding under the guest's gaze should fail.");
        int swapPenalty = riskRules.Events["failed-swap"].Crowd;
        string swapFeedback = $"Удача круп'є -{luckRules.MinigameFailureDealerPenalty} · Підозра гостей +{swapPenalty}";
        if (!HasText(missed, text => text.Contains(swapFeedback)))
            throw new InvalidOperationException("The failed swap did not display both actual penalties.");
        ButtonControl(missed, "До столу").EmitSignal(Button.SignalName.Pressed);
        string loweredLuck = $"{luckRules.DefaultDealerLuck - luckRules.MinigameFailureDealerPenalty}/100  ×1";
        if (Controls<CardView>(blackjack).Count(card => card.Face is not null) != cardsBeforeSwap ||
            !HasText(blackjack, text => text == loweredLuck) ||
            !HasText(blackjack, text => text == $"Підозра гостей  {swapPenalty}/{riskRules.Maximum}"))
            throw new InvalidOperationException("A failed swap must apply both penalties once without changing the cards.");
        GD.Print("SMOKE: PASS A failed swap lowers luck and raises suspicion once, cancellation leaves both unchanged");

        OpenTrickForTest(blackjack, "Підглянути", "micro-Memory");
        var peek = blackjack.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(peek);
        await WaitUntil(() => !peek.Challenge.Preview, "Peek did not accept digits.");
        foreach (int digit in peek.Challenge.Sequence)
            ButtonControl(peek, $"Цифра {digit + 1}").EmitSignal(Button.SignalName.Pressed);
        ButtonControl(peek, "Підтвердити код").EmitSignal(Button.SignalName.Pressed);
        ButtonControl(peek, "Підглянути").EmitSignal(Button.SignalName.Pressed);
        await Frame();
        CardView preview = Controls<CardView>(blackjack).Single(card => card.Face is not null &&
            Mathf.IsEqualApprox(card.Scale.X, 0.78f));
        Card peekedCard = preview.Face!;
        OpenTrickForTest(blackjack, "Підміна", "micro-Hold");
        var swap = blackjack.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(swap);
        for (int window = 0; window < 5 && swap.Result is null; window++)
        {
            await WaitUntil(() => swap.Result is not null || HasText(swap, text => text.StartsWith("Гість відвернувся")),
                "The swap exercise did not reach a safe window.");
            if (swap.Result is not null)
                break;
            ButtonControl(swap, "Утримувати рух").GrabFocus();
            SendKey(Key.Space, true);
            await WaitUntil(() => swap.Result is not null || HasText(swap, text => text.Contains("ось-ось повернеться")),
                "The swap exercise did not warn before the guest turned.");
            SendKey(Key.Space, false);
            if (swap.Result is null)
                await WaitUntil(() => swap.Result is not null || HasText(swap, text => text.Contains("Гість дивиться")),
                    "The guest did not turn after the warning.");
        }
        if (swap.Result is not true || Controls<CardView>(blackjack).Count(card => card.Face is not null) != cardsBeforeSwap + 1)
            throw new InvalidOperationException("The card changed before the successful exercise was confirmed.");
        ButtonControl(swap, "Підмінити карту").EmitSignal(Button.SignalName.Pressed);
        await Frame();
        if (Controls<CardView>(blackjack).Count(card => card.Face is not null) != cardsBeforeSwap + 1 ||
            Controls<CardView>(blackjack).Count(card => card.Face == peekedCard) != 1)
            throw new InvalidOperationException("The dealt peeked card must appear only in the guest's hand.");
        int gain = ReadJson<RoundLuckRules>("res://src/table/config/round-luck.json").QuietTrickGain;
        int expectedLuck = luckRules.DefaultDealerLuck - luckRules.MinigameFailureDealerPenalty + gain;
        if (!HasText(blackjack, text => text == $"{expectedLuck}/100  ×1") ||
            !HasText(blackjack, text => text.Contains("Марта · Удача 50/100")) ||
            !HasText(blackjack, text => text.Contains("Віктор · Удача 50/100")))
            throw new InvalidOperationException("A quiet swap should reward only the dealer, without draining any guest.");
        GD.Print("SMOKE: PASS Swap deals one card after victory and grants only the configured dealer luck");

        FirstTable roulette = ShowTable(null, CasinoGameType.Roulette);
        roulette.Advance();
        OpenTrickForTest(roulette, "Підготувати магніт", "micro-Timing");
        var missedMagnet = roulette.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(missedMagnet);
        ButtonControl(missedMagnet, "Подати імпульс").EmitSignal(Button.SignalName.Pressed);
        int exercisePenalty = riskRules.Events["micro-challenge-fail"].Crowd;
        if (missedMagnet.Result is not false || !HasText(missedMagnet, text =>
            text.Contains($"Удача круп'є -{luckRules.MinigameFailureDealerPenalty} · Підозра гостей +{exercisePenalty}")))
            throw new InvalidOperationException("The failed timing exercise did not display both generic penalties.");
        ButtonControl(missedMagnet, "До столу").EmitSignal(Button.SignalName.Pressed);
        if (!HasText(roulette, text => text == loweredLuck) ||
            !HasText(roulette, text => text == $"Підозра гостей  {exercisePenalty}/{riskRules.Maximum}"))
            throw new InvalidOperationException("The failed magnet exercise did not apply both penalties once.");

        await QualifyMagnetInTest(roulette);
        if (!ButtonControl(roulette, "Магніт (тримати)").IsVisibleInTree())
            throw new InvalidOperationException("The magnet stayed locked after the exercise.");
        var lockedWheel = (Control)roulette.FindChild("WheelPocketInput", owned: false);
        double maximumImpulse = ReadJson<WheelInputRules>("res://src/table/config/wheel-manipulation.json").DoseThresholds[^1];
        if (!HasText(roulette, text => text.Contains($"ще {maximumImpulse:0.00} с")))
            throw new InvalidOperationException("The full-strength impulse duration is not shown.");
        if (lockedWheel.MouseFilter != Control.MouseFilterEnum.Ignore || lockedWheel.FocusMode != Control.FocusModeEnum.None)
            throw new InvalidOperationException("The sector must stay locked after magnet preparation.");
        await ReachFullMagnetInTest(roulette);
        GD.Print("SMOKE: PASS On-target pulses reach full strength and the selected sector stays locked");
        roulette.Advance();
        ButtonControl(roulette, "Деталі").EmitSignal(Button.SignalName.Pressed);
        var rouletteDetails = roulette.FindChildren("*", "AcceptDialog", owned: false).OfType<AcceptDialog>()
            .Single(dialog => dialog.Title == "Підсумок раунду");
        if (!rouletteDetails.Visible || !rouletteDetails.DialogText.Contains("виплати") ||
            !HasText(roulette, text => text.StartsWith("Випало") && !text.Contains("виплати")))
            throw new InvalidOperationException("Roulette needs a short result and separate payout details.");
        rouletteDetails.Hide();

        FirstTable dice = ShowTable(null, CasinoGameType.Dice);
        dice.Advance();
        if (!HasText(dice, text => text.Contains($"Казино забирає ставку: {4m / 36:P0} → {0.2333m:P0}")))
            throw new InvalidOperationException("The left rim should increase the chance that the house keeps a Pass bet.");
        ButtonControl(dice, "Дальній · 5").EmitSignal(Button.SignalName.Pressed);
        if (!HasText(dice, text => text.Contains($"Казино забирає ставку: {4m / 36:P0} → {0.05m:P0}")))
            throw new InvalidOperationException("Changing the rim must update the payout forecast.");
        ButtonControl(dice, "Лівий · 1").EmitSignal(Button.SignalName.Pressed);
        OpenTrickForTest(dice, "Підготувати відскок", "micro-Trace");
        var prepareDice = dice.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        await CompleteTrace(prepareDice);
        ButtonControl(prepareDice, "До костей").EmitSignal(Button.SignalName.Pressed);
        await Frame();
        Button bounce = ButtonControl(dice, "Утримати для відскоку");
        if (bounce.Icon is null || ButtonControl(dice, "Кинути без трюку").Icon is null ||
            !ButtonControl(dice, "Правила ставок").IsVisibleInTree())
            throw new InvalidOperationException("The dice help and action icons must be available.");
        var cue = (Control)dice.FindChild("DiceReleaseCue", owned: false);
        var notice = (Control)dice.FindChild("TableNotice", owned: false);
        if (cue.GetGlobalRect().End.Y > notice.GetGlobalRect().Position.Y)
            throw new InvalidOperationException("The release cue overlaps the table notice.");
        Vector2 throwButton = bounce.GetGlobalRect().GetCenter();
        SendClick(throwButton, true);
        await ToSignal(GetTree().CreateTimer(0.48), SceneTreeTimer.SignalName.Timeout);
        if (dice.CompletedRounds != 0)
            throw new InvalidOperationException("Dice settled before the release.");
        if (!HasText(dice, label => label.Contains("Відпустіть зараз")))
            throw new InvalidOperationException("Charging did not show the release cue.");
        SendClick(throwButton, false);
        await WaitUntil(() => dice.CompletedRounds == 1, "Releasing the dice button did not settle the round.");
        GD.Print("SMOKE: PASS Dice release settles one round");

        FirstTable weakDice = ShowTable(null, CasinoGameType.Dice);
        weakDice.Advance();
        OpenTrickForTest(weakDice, "Підготувати відскок", "micro-Trace");
        var weakDicePrep = weakDice.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        await CompleteTrace(weakDicePrep);
        ButtonControl(weakDicePrep, "До костей").EmitSignal(Button.SignalName.Pressed);
        Button earlyRelease = ButtonControl(weakDice, "Утримати для відскоку");
        earlyRelease.EmitSignal(BaseButton.SignalName.ButtonDown);
        earlyRelease.EmitSignal(BaseButton.SignalName.ButtonUp);
        int dicePenalty = riskRules.Events["dice-exposed"].Crowd;
        if (weakDice.CompletedRounds != 1 || !HasText(weakDice, text => text == loweredLuck) ||
            !HasText(weakDice, text => text == $"Підозра гостей  {dicePenalty}/{riskRules.Maximum}"))
            throw new InvalidOperationException("A failed controlled throw must apply both penalties once.");
        GD.Print("SMOKE: PASS A failed controlled throw lowers luck and raises suspicion");

        FirstTable regularDice = ShowTable(null, CasinoGameType.Dice);
        regularDice.Advance();
        if (!HasText(regularDice, label => label.Contains("Прохід: 2, 3, 12 → казино")) ||
            !HasText(regularDice, label => label.Contains("Дубль: різні → казино")))
            throw new InvalidOperationException("Dice table felt must always show clear rules for Pass and Double bets.");
        ButtonControl(regularDice, "Правила ставок").EmitSignal(Button.SignalName.Pressed);
        var diceRules = regularDice.FindChildren("*", "AcceptDialog", owned: false).OfType<AcceptDialog>()
            .Single(dialog => dialog.Title == "Ставки в костях");
        if (!diceRules.Visible || !diceRules.DialogText.Contains("виплата ×4") ||
            !diceRules.DialogText.Contains("7 або 11") || !HasText(regularDice, label => label.Contains("· ставка")))
            throw new InvalidOperationException("Dice rules must be available without obscuring individual stakes.");
        diceRules.Hide();
        ButtonControl(regularDice, "Кинути без трюку").EmitSignal(Button.SignalName.Pressed);
        await Frame();
        await Frame();
        var diceAim = (Control)regularDice.FindChild("DiceAim", owned: false);
        if (regularDice.CompletedRounds != 1 || diceAim.Visible)
            throw new InvalidOperationException("The ordinary dice result was replaced by the aiming display.");
        GD.Print("SMOKE: PASS Dice bet rules, stake labels, and ordinary result stays visible");

        LaunchFromCatalog("deck");
        Control deck = _screenHost.GetChild<Control>(0);
        StartExercise(deck);
        ulong deckTimeout = (ulong)((ReadJson<DeckSpreadConfig>("res://src/table/config/deck-check.json").PreviewSeconds + 2.5) * 1000);
        await WaitUntil(() => HasText(deck, label => label.StartsWith("Віяло складено")), "Deck preview did not reach the answer.", deckTimeout);
        if (Controls<CardView>(deck).Any(card => card.Face is not null))
            throw new InvalidOperationException("Card faces stayed visible during the answer.");
        SendKey(Key.Enter, true);
        SendKey(Key.Enter, false);
        await WaitUntil(() => HasText(deck, label => label.StartsWith("Вірно!") || label.StartsWith("Помилка!")),
            "Enter did not submit the focused deck answer.");
        GD.Print("SMOKE: PASS Deck faces hidden and answer submitted with Enter");

        FirstTable firstShift = ShowTable(null, null, saveProgress: false);
        PlayFirstRound(firstShift);
        if (firstShift.HasNode("ShiftInterlude"))
            throw new InvalidOperationException("An honest round unexpectedly opened a trick exercise.");
        ButtonControl(firstShift, "Автомат удачі").EmitSignal(Button.SignalName.Pressed);
        var slot = firstShift.GetNode<LuckGameOverlay>("ShiftInterlude");
        firstShift.Advance();
        if (firstShift.CompletedRounds != 1 || !slot.IsInsideTree())
            throw new InvalidOperationException("Opening an interlude must preserve the current shift and round count.");
        ButtonControl(slot, "Крутити барабани").EmitSignal(Button.SignalName.Pressed);
        await WaitUntil(() => HasText(slot, label => label.StartsWith("Удача круп'є") && label.Contains('→')),
            "The slot reels did not reveal the luck outcome.");
        ButtonControl(slot, "До зміни").EmitSignal(Button.SignalName.Pressed);
        if (firstShift.HasNode("ShiftInterlude") || firstShift.CompletedRounds != 1)
            throw new InvalidOperationException("Closing the slot game did not return to the same shift.");

        FirstTable coinTable = ShowTable(null, null, saveProgress: false);
        ButtonControl(coinTable, "Монетка удачі").EmitSignal(Button.SignalName.Pressed);
        var coin = coinTable.GetNode<LuckGameOverlay>("ShiftInterlude");
        Button secondGuest = Controls<Button>(coin).First(button => button.IsVisibleInTree() && button.Text.StartsWith("Віктор"));
        secondGuest.EmitSignal(Button.SignalName.Pressed);
        ButtonControl(coin, "Решка").EmitSignal(Button.SignalName.Pressed);
        await WaitUntil(() => HasText(coin, label => label.StartsWith("Удача гостя · Віктор") && label.Contains('→')),
            "The coin toss did not reveal the chosen second guest's luck.");
        ButtonControl(coin, "До зміни").EmitSignal(Button.SignalName.Pressed);
        if (!HasText(coinTable, label => label.Contains("Марта · Удача 50/100")) ||
            HasText(coinTable, label => label.Contains("Віктор · Удача 50/100")))
            throw new InvalidOperationException("The coin toss did not target only the selected second guest.");
        GD.Print("SMOKE: PASS Optional slot reels, any-guest coin toss and return to the table");
        await Frame();
    }

    private async Task CheckStaticGuestPortraits()
    {
        FirstTable table = ShowTable(null, CasinoGameType.Blackjack);
        var guest = table.FindChildren("*", "Node2D", owned: false).OfType<GuestPortraitActor>().First();
        var sprite = guest.GetChild<Sprite2D>(0);
        Transform2D original = sprite.Transform;
        Texture2D expression = sprite.Texture;
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        guest.SetMood(2);
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        if (sprite.Transform != original || sprite.Texture == expression)
            throw new InvalidOperationException("Guest expressions must change without moving the sprite.");
        GD.Print("SMOKE: PASS Guest portraits stay fixed while their expressions change");
    }

    private void CheckRandomTrickPool()
    {
        string[] expected = ReadJson<MinigameCatalogEntry[]>("res://src/screens/config/minigames.json")
            .Where(entry => entry.Id is not ("cards" or "wheel" or "dice")).Select(entry => entry.Id).ToArray();
        string[] blackjackActions = { "Підглянути", "Перекласти нагору", "Підміна" };
        foreach (CasinoGameType mode in Enum.GetValues<CasinoGameType>())
        {
            FirstTable table = ShowTable(null, mode);
            table.Advance();
            if (mode == CasinoGameType.Blackjack)
                table.Advance();

            string[] draw = new string[expected.Length * 2];
            for (int attempt = 0; attempt < draw.Length; attempt++)
            {
                string action = mode switch
                {
                    CasinoGameType.Blackjack => blackjackActions[attempt % blackjackActions.Length],
                    CasinoGameType.Roulette => "Підготувати магніт",
                    _ => "Підготувати відскок"
                };
                ButtonControl(table, action).EmitSignal(Button.SignalName.Pressed);
                Control exercise = table.GetNode<Control>("ShiftInterlude");
                draw[attempt] = exercise.GetMeta("exercise_id").AsString();
                ButtonControl(exercise, "Відмовитися").EmitSignal(Button.SignalName.Pressed);
                if (table.HasNode("ShiftInterlude") || table.CompletedRounds != 0 ||
                    !HasText(table, label => label == "50/100  ×1"))
                    throw new InvalidOperationException("Declining an exercise changed the round or luck.");
            }

            if (!draw.Take(expected.Length).ToHashSet().SetEquals(expected) ||
                !draw.Skip(expected.Length).ToHashSet().SetEquals(expected) ||
                draw[expected.Length - 1] == draw[expected.Length])
                throw new InvalidOperationException($"{mode} did not use the full shuffled exercise pool without repeats.");
        }
        GD.Print("SMOKE: PASS Every table draws all catalog exercises from the same shuffled pool");
    }

    private async Task CheckStandaloneExercisesAsTricks()
    {
        var deckRules = ReadJson<DeckSpreadConfig>("res://src/table/config/deck-check.json");
        FirstTable deckTable = ShowTable(null, CasinoGameType.Blackjack);
        deckTable.Advance();
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            var expected = new DeckSpreadCheck(deckRules, new SeededRandom(deckTable.TrickSeed(attempt)),
                deckTable.ExtendedTiming);
            int correct = expected.Options.ToList().IndexOf(expected.Missing);
            OpenTrickForTest(deckTable, "Підглянути", "deck");
            var exercise = deckTable.GetNode<DeckCheckOverlay>("ShiftInterlude");
            StartExercise(exercise);
            double preview = deckRules.PreviewSeconds + (deckTable.ExtendedTiming ? deckRules.ExtendedBonus : 0);
            await ToSignal(GetTree().CreateTimer(preview + 0.15), SceneTreeTimer.SignalName.Timeout);
            var answers = (Control)exercise.FindChild("DeckAnswers", owned: false);
            bool pass = attempt == 2;
            answers.GetChild<Button>(pass ? correct : (correct + 1) % expected.Options.Count)
                .EmitSignal(Button.SignalName.Pressed);
            if (exercise.Result != pass)
                throw new InvalidOperationException("The deck answer did not resolve the underlying trick.");
            ButtonControl(exercise, pass ? "Підглянути" : "До столу").EmitSignal(Button.SignalName.Pressed);
            if (HasText(deckTable, label => label.StartsWith("Підглядання вдалося")) != pass)
                throw new InvalidOperationException("A deck answer unlocked the wrong action.");
        }

        var coinRules = ReadJson<CoinFlickConfig>("res://src/table/config/coin-flick.json").ForTrick();
        FirstTable coinTable = ShowTable(null, CasinoGameType.Blackjack);
        coinTable.Advance();
        OpenTrickForTest(coinTable, "Підглянути", "coins");
        var coins = coinTable.GetNode<CoinFlickOverlay>("ShiftInterlude");
        if (Controls<HSlider>(coins).Any())
            throw new InvalidOperationException("Coin flick must not show angle or power sliders.");
        if (!HasText(coins, label => label.Contains("Круп'є (Ви) виграє") && label.Contains("Гість виграє") && label.Contains("Рикошет від склянки")))
            throw new InvalidOperationException("Coin flick must clearly explain when croupier and guest win and the ricochet bonus.");
        ButtonControl(coins, "Почати партію").EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().NotifyMouseEntered();
        var flickBoard = (Control)coins.FindChild("FlickBoard", owned: false);
        Vector2 configured = new((float)coinRules.Width, (float)coinRules.Height);
        float flickScale = Math.Min(flickBoard.Size.X / configured.X, flickBoard.Size.Y / configured.Y);
        Vector2 CoinGlobal(FlickPoint point) => flickBoard.GetGlobalTransformWithCanvas() *
            ((flickBoard.Size - configured * flickScale) / 2 + new Vector2((float)point.X, (float)point.Y) * flickScale);

        bool checkedSingleHitNotWin = false;
        ulong matchDeadline = Time.GetTicksMsec() + 15000;
        while (coins.Result is null && Time.GetTicksMsec() < matchDeadline)
        {
            if (coins.Game.State == FlickState.Aiming && coins.Game.Actor == 0)
            {
                if (coins.Game.PlayerScore == 1)
                    checkedSingleHitNotWin = true;
                FlickShot shot = FindCleanShot(coins.Game, coinRules);
                FlickPoint sourcePos = coins.Game.Coins[shot.Source].Position;
                Vector2 start = CoinGlobal(sourcePos);
                Vector2 pull = new Vector2((float)Math.Cos(shot.Angle), (float)Math.Sin(shot.Angle)) * (float)(shot.Power * 110.0) * flickScale;
                SendClick(start, true);
                MovePointer(start - pull);
                SendClick(start - pull, false);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (!checkedSingleHitNotWin)
            throw new InvalidOperationException("A single direct hit should not immediately win the coin flick trick.");
        if (coins.Result is not true)
            throw new InvalidOperationException("Clean drag shots did not win the multi-point coin flick trick.");
        ButtonControl(coins, "Підглянути").EmitSignal(Button.SignalName.Pressed);
        GetViewport().NotifyMouseExited();
        if (!HasText(coinTable, label => label.StartsWith("Підглядання вдалося")))
            throw new InvalidOperationException("Coin flick did not unlock the action.");
        GD.Print("SMOKE: PASS Deck and multi-point drag coin flick resolve table tricks");
    }

    private static FlickShot FindCleanShot(CoinFlick game, CoinFlickConfig rules)
    {
        var sources = game.Coins.Where(coin => coin.Available && (!game.Chain || coin.Id == game.Selected));
        foreach (FlickCoin source in sources)
        {
            foreach (FlickCoin target in game.Coins.Where(coin => coin.Available && coin.Id != source.Id))
            {
                FlickPoint direction = target.Position - source.Position;
                double angle = Mathf.PosMod(Math.Atan2(direction.Y, direction.X), Math.Tau);
                double distance = Math.Max(0, direction.Length - 2 * rules.Radius);
                double power = Math.Clamp(Math.Sqrt(2 * rules.Friction * (distance + 8)) / rules.MaximumSpeed, rules.MinimumPower, 0.98);
                var shot = new FlickShot(source.Id, angle, power, false);
                FlickForecast result = game.Forecast(shot);
                if (result.Accepted && result.Result is { Awarded: > 0 })
                    return shot;
            }
        }
        throw new InvalidOperationException("No clean coin-flick shot was found in the test layout.");
    }

    private async Task CheckLuckAtEachTable()
    {
        foreach (CasinoGameType mode in Enum.GetValues<CasinoGameType>())
        {
            var example = new ShiftCheckpoint(0, 19, 0, 0m, 0m, 94, 2, 0, 0);
            FirstTable table = ShowTable(example, mode, saveProgress: false);
            table.Advance();
            if (!HasText(table, text => text == "92% · круп'є"))
                throw new InvalidOperationException($"The {mode} HUD did not show the active round's 92% influence chance.");
            if (mode == CasinoGameType.Blackjack)
            {
                ButtonControl(table, "Про удачу").EmitSignal(Button.SignalName.Pressed);
                AcceptDialog help = table.FindChildren("*", "AcceptDialog", owned: false).OfType<AcceptDialog>()
                    .Single(dialog => dialog.Title == "Як працює удача");
                if (!help.Visible || !help.DialogText.Contains("92%") || !help.DialogText.Contains("чайові"))
                    throw new InvalidOperationException("The luck help does not explain influence and the series multiplier.");
                help.Hide();
            }
            PlayFirstRound(table);
            ButtonControl(table, "Деталі").EmitSignal(Button.SignalName.Pressed);
            AcceptDialog details = table.FindChildren("*", "AcceptDialog", owned: false).OfType<AcceptDialog>()
                .Single(dialog => dialog.Title == "Підсумок раунду");
            if (!details.DialogText.Contains("Удача круп'є спрацювала (92%)"))
                throw new InvalidOperationException($"The {mode} result did not explain how high luck affected it.");
            details.Hide();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GD.Print("SMOKE: PASS The same 94 vs 2 luck affects all three tables and reports why");
    }

    private async Task QualifyMagnetInTest(FirstTable table)
    {
        OpenTrickForTest(table, "Підготувати магніт", "micro-Timing");
        var magnet = table.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(magnet);
        ulong deadline = Time.GetTicksMsec() + 6500;
        while (magnet.Result is null && Time.GetTicksMsec() < deadline)
        {
            if (HasText(magnet, text => text.StartsWith("Подайте імпульс зараз")))
                ButtonControl(magnet, "Подати імпульс").EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (magnet.Result is not true)
            throw new InvalidOperationException("The timed magnet exercise did not record the required hits.");
        ButtonControl(magnet, "До колеса").EmitSignal(Button.SignalName.Pressed);
    }

    private async Task ReachFullMagnetInTest(FirstTable table)
    {
        Button magnet = ButtonControl(table, "Магніт (тримати)");
        bool held = false;
        ulong deadline = Time.GetTicksMsec() + 11000;
        while (!HasText(table, text => text.StartsWith("Максимум.")) && Time.GetTicksMsec() < deadline)
        {
            bool contact = HasText(table, text => text.StartsWith("Мітка в дузі. Тримайте магніт."));
            if (contact != held)
            {
                held = contact;
                magnet.EmitSignal(held ? Button.SignalName.ButtonDown : Button.SignalName.ButtonUp);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (held)
            magnet.EmitSignal(Button.SignalName.ButtonUp);
        if (!HasText(table, text => text.StartsWith("Максимум.")) ||
            HasText(table, text => text.Contains("Перегрів помітили")))
            throw new InvalidOperationException("Holding only in the arc did not produce a clean full-strength impulse.");
    }

    private async Task CheckRoulettePocketSelection()
    {
        FirstTable roulette = ShowTable(null, CasinoGameType.Roulette);
        roulette.Advance();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var input = (Control)roulette.FindChild("WheelPocketInput", owned: false);
        GetViewport().NotifyMouseEntered();
        Vector2 pocket = input.Size / 2 + Vector2.FromAngle(Mathf.Tau / 37 - Mathf.Pi / 2) * 134;
        Vector2 click = input.GetGlobalTransformWithCanvas() * pocket;
        SendClick(click, true);
        SendClick(click, false);
        if (!HasText(roulette, text => text.StartsWith("Сектор магніту 32: 26, 0, 32, 15, 19")))
            throw new InvalidOperationException("Clicking the 32 pocket did not select its wheel neighbors.");
        SendKey(Key.Left, true);
        SendKey(Key.Left, false);
        if (!HasText(roulette, text => text.StartsWith("Сектор магніту 0: 3, 26, 0, 32, 15")))
            throw new InvalidOperationException("Left on the focused wheel did not select the adjacent pocket.");
        foreach (int number in RouletteGame.Wheel.Skip(1).Append(0))
        {
            SendKey(Key.Right, true);
            SendKey(Key.Right, false);
            if (!HasText(roulette, text => text.StartsWith($"Сектор магніту {number}:")))
                throw new InvalidOperationException($"The wheel did not select pocket {number} in order.");
        }
        Button recommended = Controls<Button>(roulette).Single(button =>
            button.IsVisibleInTree() && button.Text.StartsWith("До рекомендованого сектора "));
        recommended.EmitSignal(Button.SignalName.Pressed);
        if (!HasText(roulette, text => text.Contains("Цей сектор дає найменші середні виплати")))
            throw new InvalidOperationException("The recommended sector could not be restored.");
        GetViewport().NotifyMouseExited();
        GD.Print("SMOKE: PASS Roulette wheel selects pockets by mouse and arrow keys");
    }

    private static bool HasText(Control screen, Func<string, bool> match) =>
        Controls<Label>(screen).Any(label => label.IsVisibleInTree() && match(label.Text));

    private static Button ButtonControl(Control screen, string text) =>
        Controls<Button>(screen).First(button => button.IsVisibleInTree() && button.Text == text);

    private static void OpenTrickForTest(FirstTable table, string button, string exerciseId)
    {
        table.NextTrickExerciseForTest = TableExercise.Find(exerciseId)
            ?? throw new InvalidOperationException($"Unknown exercise fixture {exerciseId}.");
        ButtonControl(table, button).EmitSignal(Button.SignalName.Pressed);
    }

    private static void StartExercise(Control exercise) =>
        ButtonControl(exercise, "Готовий").EmitSignal(Button.SignalName.Pressed);

    private async Task CompleteTrace(MicroChallengeOverlay trace)
    {
        StartExercise(trace);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var traceBoard = (Control)trace.FindChild("TraceBoard", owned: false);
        var path = trace.Challenge.TracePoints;
        float aspect = (float)trace.Challenge.Rules.TraceAspect;
        float height = Math.Min(traceBoard.Size.Y, traceBoard.Size.X / aspect);
        Vector2 area = new(height * aspect, height);
        Vector2 TracePosition(SleightPoint point) => traceBoard.GetGlobalTransformWithCanvas() *
            ((traceBoard.Size - area) / 2 + new Vector2((float)point.X, (float)point.Y) * area);
        SendClick(TracePosition(path[0]), true);
        for (int i = 1; i < path.Count; i++)
        {
            int passed = i + 1;
            MovePointer(TracePosition(path[i]));
            ulong deadline = Time.GetTicksMsec() + 2000;
            while (!HasText(trace, label => label.EndsWith($"Крок {passed}") || label.StartsWith("Успіх!")))
            {
                if (Time.GetTicksMsec() >= deadline)
                    throw new InvalidOperationException($"Dragging the trace coin did not reach checkpoint {i}.");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        SendClick(TracePosition(path[^1]), false);
        if (!HasText(trace, label => label.StartsWith("Успіх!")))
            throw new InvalidOperationException("The trace did not complete after the last checkpoint.");
    }

    private static void PlayFirstRound(FirstTable table)
    {
        for (int step = 0; table.CompletedRounds == 0 && step < 30; step++)
            table.Advance();
        if (table.CompletedRounds != 1)
            throw new InvalidOperationException("Could not reach the first round's interlude.");
    }

    private static IEnumerable<T> Controls<T>(Node screen) where T : Control =>
        screen.FindChildren("*", typeof(T) == typeof(CardView) ? "PanelContainer" : typeof(T).Name, owned: false).OfType<T>();

    private void SendKey(Key key, bool pressed, bool echo = false)
    {
        using var input = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, Echo = echo };
        GetViewport().PushInput(input, inLocalCoords: true);
    }

    private void SendClick(Vector2 position, bool pressed)
    {
        using var input = new InputEventMouseButton
        {
            Position = position,
            GlobalPosition = position,
            ButtonIndex = MouseButton.Left,
            ButtonMask = pressed ? MouseButtonMask.Left : 0,
            Pressed = pressed
        };
        GetViewport().PushInput(input, inLocalCoords: true);
    }

    private void MovePointer(Vector2 position)
    {
        using var motion = new InputEventMouseMotion
        {
            Position = position,
            GlobalPosition = position,
            ButtonMask = MouseButtonMask.Left
        };
        GetViewport().PushInput(motion, inLocalCoords: true);
    }
}
