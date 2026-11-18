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
    private async Task CheckStaticGuestPortraits()
    {
        var scene = GD.Load<PackedScene>("res://src/table/FirstTable.tscn");
        var table = scene.Instantiate<FirstTable>();
        table.PracticeTableMode = CasinoGameType.Blackjack;
        var guest = table.GetNode<GuestPortraitActor>("%Portrait1");
        var plate = table.GetNode<Panel>("%Seat1");
        var chips = table.GetNode<ChipStackActor>("%Chips1");
        Vector2 portraitPosition = guest.Position + new Vector2(17, 9);
        Vector2 platePosition = plate.Position + new Vector2(11, -4);
        Vector2 chipPosition = chips.Position + new Vector2(5, 13);
        Vector2 plateSize = plate.Size + new Vector2(16, 4);
        guest.Position = portraitPosition;
        plate.Position = platePosition;
        plate.Size = plateSize;
        chips.Position = chipPosition;

        SetScreen(table);
        table.StartNewCampaign(seed: 19);
        Vector2 twoGuestOffset = new(100, 0);
        if (guest.Position != portraitPosition + twoGuestOffset || plate.Position != platePosition + twoGuestOffset
            || chips.Position != chipPosition + twoGuestOffset || plate.Size != plateSize)
            throw new InvalidOperationException("The two-guest layout discarded scene edits.");

        table.Advance();
        table.Advance();
        await ToSignal(GetTree().CreateTimer(CardView.TravelSeconds + 0.15), SceneTreeTimer.SignalName.Timeout);
        Vector2 firstCard = guest.Position + new Vector2(-96, 146);
        if (!Controls<CardView>(table).Any(card => card.Face is not null && card.Position.IsEqualApprox(firstCard)))
            throw new InvalidOperationException("A dealt card did not follow the edited seat position.");
        if (plate.Size != plateSize + new Vector2(0, 12))
            throw new InvalidOperationException("The stake row did not preserve the base plate size.");

        table.StartNewCampaign(shiftIndex: 2, seed: 19);
        if (guest.Position != portraitPosition || plate.Position != platePosition || chips.Position != chipPosition
            || plate.Size != plateSize)
            throw new InvalidOperationException("The three-guest layout discarded scene edits.");
        GD.Print("SMOKE: PASS Scene seat positions and sizes flow through the campaign layout");

        var head = guest.GetNode<Sprite2D>("Head");
        Transform2D original = head.Transform;
        var thresholds = ReadJson<RiskAlertThresholds>("res://src/risk/config/alerts.json");
        int maximum = ReadJson<RiskSettings>("res://src/risk/config/first-shift.json").Maximum;
        int caution = (int)Math.Ceiling(maximum * thresholds.CautionPercent / 100d);
        int danger = (int)Math.Ceiling(maximum * thresholds.DangerPercent / 100d);

        void CheckPortrait(int suspicion, string atlas)
        {
            table.RestoreCheckpoint(new ShiftCheckpoint(0, 19, 1, 0, 0, 50, 50, maximum, suspicion));
            var texture = (AtlasTexture)head.Texture;
            if (head.Transform != original || texture.Atlas.ResourcePath != $"res://assets/art/reference/{atlas}.png")
                throw new InvalidOperationException($"Expected {atlas} at suspicion {suspicion}/{maximum}, got {texture.Atlas.ResourcePath}.");
        }

        CheckPortrait(caution - 1, "clients-noir-v1");
        CheckPortrait(caution, "clients-watching-v1");
        CheckPortrait(danger - 1, "clients-watching-v1");
        CheckPortrait(danger, "clients-alarmed-v1");
        CheckPortrait(maximum, "clients-alarmed-v1");
        CheckPortrait(0, "clients-noir-v1");
        GD.Print("SMOKE: PASS Guest portraits follow crowd alerts without moving");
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
}
