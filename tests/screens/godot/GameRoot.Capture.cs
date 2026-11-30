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
    private async void RunScreenCapture()
    {
        int exitCode = 1;
        try
        {
            string outDir = System.Environment.GetEnvironmentVariable("HOUSE_CAPTURE_DIR")
                ?? ProjectSettings.GlobalizePath("user://captures");
            Directory.CreateDirectory(outDir);

            async Task Snap(string name, double waitSec = 0.25)
            {
                await ToSignal(GetTree().CreateTimer(waitSec), SceneTreeTimer.SignalName.Timeout);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                string file = Path.Combine(outDir, name + ".png");
                Error error = GetViewport().GetTexture().GetImage().SavePng(file);
                if (error != Error.Ok)
                    throw new IOException($"Could not write {file}: {error}.");
                GD.Print("CAPTURED: " + file);
            }

            ShowMainMenu();
            await Snap("01-menu");

            FirstTable training = ShowTraining();
            await Snap("02-training-briefing");
            training.Advance();
            training.Advance();
            await Snap("29-training-blackjack");

            ShowGuide();
            await Snap("03-guide");

            FirstTable lucky = ShowTable(new ShiftCheckpoint(0, 19, 0, 0m, 0m, 94, 2, 0, 0),
                CasinoGameType.Blackjack, saveProgress: false);
            PlayFirstRound(lucky);
            await Snap("31-luck-blackjack");

            ShowCatalog();
            await Snap("04-catalog");

            ShowSettings();
            await Snap("05-settings");

            FirstTable regular = ShowTable(null, null, saveProgress: false);
            regular.Advance();
            await Snap("32-regular-shift");

            FirstTable bj = ShowTable(null, CasinoGameType.Blackjack);
            bj.Advance(); // start round + bets
            bj.Advance(); // deal cards
            await Snap("19-blackjack-deal", 0.12);
            await Snap("06-blackjack", 0.35);

            FirstTable wheel = ShowTable(null, CasinoGameType.Roulette);
            wheel.Advance(); // start roulette round
            await Snap("07-roulette", 0.35);
            await QualifyMagnetInTest(wheel);
            await ReachFullMagnetInTest(wheel);
            await Snap("30-magnet-full");

            FirstTable dice = ShowTable(null, CasinoGameType.Dice);
            dice.Advance(); // start dice round
            await Snap("08-dice", 0.35);
            OpenTrickForTest(dice, "Підготувати відскок", "micro-Trace");
            var diceExercise = dice.GetNode<MicroChallengeOverlay>("ShiftInterlude");
            await Snap("26-dice-preparation");
            await CompleteTrace(diceExercise);
            ButtonControl(diceExercise, "До костей").EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Vector2 bounce = ButtonControl(dice, "Утримати для відскоку").GetGlobalRect().GetCenter();
            SendClick(bounce, true);
            await Snap("20-dice-hold", 0.4);
            SendClick(bounce, false);

            LaunchFromCatalog("coins");
            Control coins = _screenHost.GetChild<Control>(0);
            await Snap("09-coin-flick-ready");
            ButtonControl(coins, "Почати партію").EmitSignal(Button.SignalName.Pressed);
            await Snap("09-coin-flick", 0.3);

            LaunchFromCatalog("deck");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("10-deck-check", 0.3);

            LaunchFromCatalog("micro-Hold");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("11-micro-hold", 0.3);

            await Snap("12-micro-warning", 0.6);
            LaunchFromCatalog("micro-Memory");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("13-micro-memory");
            LaunchFromCatalog("micro-Track");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("14-micro-track");
            LaunchFromCatalog("micro-Search");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("15-micro-search");
            LaunchFromCatalog("micro-Trace");
            StartExercise(_screenHost.GetChild<Control>(0));
            await Snap("16-micro-trace");

            LaunchFromCatalog("deck");
            StartExercise(_screenHost.GetChild<Control>(0));
            double deckWait = ReadJson<DeckSpreadConfig>("res://src/table/config/deck-check.json").PreviewSeconds + 0.25;
            await Snap("17-deck-answer", deckWait);

            FirstTable summary = ShowTable(null, null, saveProgress: false);
            for (int step = 0; !summary.IsShiftFinished && step < 50; step++)
                summary.Advance();
            if (!summary.IsShiftFinished)
                throw new InvalidOperationException("Could not reach the shift summary.");
            await Snap("18-shift-summary");

            FirstTable firstShift = ShowTable(null, null, saveProgress: false);
            PlayFirstRound(firstShift);
            ButtonControl(firstShift, "Автомат удачі").EmitSignal(Button.SignalName.Pressed);
            var slot = firstShift.GetNode<LuckGameOverlay>("ShiftInterlude");
            ButtonControl(slot, "Крутити барабани").EmitSignal(Button.SignalName.Pressed);
            await Snap("22-slot-spin", 0.35);
            await Snap("23-slot-result", 1);

            FirstTable coinTable = ShowTable(null, null, saveProgress: false);
            ButtonControl(coinTable, "Монетка удачі").EmitSignal(Button.SignalName.Pressed);
            var coin = coinTable.GetNode<LuckGameOverlay>("ShiftInterlude");
            ButtonControl(coin, "Герб").EmitSignal(Button.SignalName.Pressed);
            await Snap("24-coin-flip", 0.38);
            await Snap("25-coin-result", 0.8);

            FirstTable swapTable = ShowTable(null, CasinoGameType.Blackjack);
            swapTable.Advance();
            swapTable.Advance();
            ButtonControl(swapTable, "Підміна").EmitSignal(Button.SignalName.Pressed);
            await Snap("21-swap-exercise");

            FirstTable missedTrick = ShowTable(null, CasinoGameType.Roulette);
            missedTrick.Advance();
            OpenTrickForTest(missedTrick, "Підготувати магніт", "micro-Timing");
            var missedExercise = missedTrick.GetNode<MicroChallengeOverlay>("ShiftInterlude");
            StartExercise(missedExercise);
            ButtonControl(missedExercise, "Подати імпульс").EmitSignal(Button.SignalName.Pressed);
            await Snap("27-trick-failure");

            GD.Print("CAPTURE COMPLETE");
            exitCode = 0;
        }
        catch (Exception ex)
        {
            GD.PushError($"CAPTURE FAILED: {ex}");
        }
        finally
        {
            RemoveTestProfile();
            await QuitAfterAudioStops(exitCode);
        }
    }
}
