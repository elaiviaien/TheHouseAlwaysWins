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
    private void CheckDiceHoldAssistance()
    {
        FirstTable table = ShowTable(null, CasinoGameType.Dice);
        table.ExtendedTiming = true;
        table.Advance();
        OpenTrickForTest(table, "Підготувати відскок", "micro-Hold");
        var exercise = table.GetNode<MicroChallengeOverlay>("ShiftInterlude");
        StartExercise(exercise);

        using var assist = System.Text.Json.JsonDocument.Parse(
            Godot.FileAccess.GetFileAsString("res://src/table/config/micro-challenge-assists.json"));
        double assistedHold = assist.RootElement.GetProperty("holdSeconds").GetDouble();
        exercise.Challenge.Holding = true;
        exercise.Challenge.Tick(assistedHold + 0.01, paused: false);
        if (exercise.Result is not true)
            throw new InvalidOperationException("The dice trick did not apply extended timing to the Hold exercise.");
        GD.Print("SMOKE: PASS Hold keeps extended timing when drawn for the dice trick");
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
        CheckDiceHoldAssistance();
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
        var stack = blackjack.GetNode<ChipStackActor>("%Chips1");
        int chipCount = stack.GetChildren().OfType<Node2D>().Count(node => node.Visible);
        stack.SetCount(0);
        stack.SetCount(chipCount);
        var chip = stack.GetChild<Node2D>(chipCount - 1);
        Vector2 pausedChip = chip.Position;
        blackjack.TogglePause();
        Vector2 pausedHand = hand.Position;
        Vector2 pausedCard = cardInFlight.Position;
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (pausedChip != chip.Position || pausedHand != hand.Position || pausedCard != cardInFlight.Position)
            throw new InvalidOperationException("A chip, hand or card moved while paused.");
        blackjack.TogglePause();
        await WaitUntil(() => pausedChip != chip.Position && pausedHand != hand.Position && pausedCard != cardInFlight.Position,
            "The chip, dealer hand and card did not resume together.");
        GD.Print("SMOKE: PASS Chip, dealer hand and dealt card freeze and resume together");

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

        FirstTable coinTable = ShowTable(null, null);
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
        var coinSave = LoadCheckpoint();
        if (coinSave?.GuestLuck is not { Length: 2 } luck || luck[0] == luck[1] || coinSave.LuckGameUsed != true)
            throw new InvalidOperationException("The coin toss lost individual luck or the used turn.");
        var resumed = ShowTable(coinSave, null);
        if (!HasText(resumed, label => label.Contains($"Віктор · Удача {luck[1]}/100")) ||
            Controls<Button>(resumed).Any(button => button.IsVisibleInTree() && button.Text == "Монетка удачі"))
            throw new InvalidOperationException("Continue changed the guest's luck or allowed a second toss.");
        PlayFirstRound(resumed);
        var firstSave = LoadCheckpoint() ?? throw new InvalidOperationException("Missing first round.");
        FinishRoundInTest(resumed, 1);
        var uninterrupted = LoadCheckpoint() ?? throw new InvalidOperationException("Missing second round.");
        var streak = firstSave with { TrickStreak = 1 };
        var streakTable = ShowTable(streak, null);
        FinishRoundInTest(streakTable, 1);
        if (LoadCheckpoint()?.TrickStreak != 1)
            throw new InvalidOperationException("Continue lost the quiet trick streak.");
        var afterRound = ShowTable(firstSave, null);
        ButtonControl(afterRound, "Монетка удачі");
        FinishRoundInTest(afterRound, 1);
        if (ShiftCheckpointStore.Serialize(uninterrupted) != File.ReadAllText(_checkpointPath))
            throw new InvalidOperationException("Playing the second round after Continue changed the outcome.");
        GD.Print("SMOKE: PASS Continue preserves individual luck and unlocks the next turn");
        GD.Print("SMOKE: PASS Optional slot reels, any-guest coin toss and return to the table");
        await Frame();
    }
}
