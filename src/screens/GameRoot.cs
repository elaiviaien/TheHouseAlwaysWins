using System.Text.Json;
using Godot;
using House.Core;
using House.Screens.Logic;
using House.Table;
using House.Table.Logic;

namespace House.Screens;

public partial class GameRoot : Control
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private AudioController _audio = null!;
    private Control _screenHost = null!;
    private SettingsConfig _settingsConfig = null!;
    private SettingsStore _settingsStore = null!;
    private PlayerSettings _playerSettings = null!;
    private string _checkpointPath = "";
    private bool _verificationMode;

    private int NextSeed(int fixedSeed) => _verificationMode ? fixedSeed : Random.Shared.Next();

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);

        _audio = new AudioController();
        AddChild(_audio);

        _screenHost = new Control();
        _screenHost.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_screenHost);

        _settingsConfig = ReadJson<SettingsConfig>("res://src/screens/config/settings.json");
        _settingsConfig.Validate();

        string userDir = ProjectSettings.GlobalizePath("user://");
        _settingsStore = new SettingsStore(Path.Combine(userDir, "settings.json"));
        _checkpointPath = Path.Combine(userDir, "checkpoint.json");

        try
        {
            _playerSettings = _settingsStore.Load(_settingsConfig) ?? _settingsConfig.Defaults;
        }
        catch
        {
            _playerSettings = _settingsConfig.Defaults;
        }

        ApplySettings(_playerSettings);

        bool smoke = OS.GetCmdlineUserArgs().Contains("--smoke-test")
            || OS.GetCmdlineArgs().Contains("--smoke-test")
            || System.Environment.GetEnvironmentVariable("HOUSE_SMOKE_TEST") == "1";

        bool capture = OS.GetCmdlineUserArgs().Contains("--capture-screens")
            || OS.GetCmdlineArgs().Contains("--capture-screens")
            || System.Environment.GetEnvironmentVariable("HOUSE_CAPTURE_SCREENS") == "1";

        _verificationMode = capture || smoke;
        if (capture)
        {
            CallDeferred(nameof(RunScreenCapture));
            return;
        }

        if (smoke)
        {
            CallDeferred(nameof(RunAutomatedSmoke));
            return;
        }

        ShowMainMenu();
    }

    private void ApplySettings(PlayerSettings settings)
    {
        _playerSettings = settings;
        _audio.ApplySettings(settings);
        bool fullscreen = DisplayServer.WindowGetMode() is
            DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (fullscreen != settings.Fullscreen)
            DisplayServer.WindowSetMode(settings.Fullscreen
                ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
    }

    private void SetScreen(Control screen)
    {
        foreach (Node child in _screenHost.GetChildren())
        {
            _screenHost.RemoveChild(child);
            child.QueueFree();
        }
        screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _screenHost.AddChild(screen);
    }

    private bool HasCheckpoint() => File.Exists(_checkpointPath);

    private ShiftCheckpoint? LoadCheckpoint()
    {
        if (!File.Exists(_checkpointPath))
            return null;
        return ShiftCheckpointStore.Deserialize(File.ReadAllText(_checkpointPath));
    }

    private void SaveCheckpoint(ShiftCheckpoint cp)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_checkpointPath)!);
        File.WriteAllText(_checkpointPath, ShiftCheckpointStore.Serialize(cp));
    }

    private void ShowMainMenu()
    {
        var menu = new MainMenuScreen(HasCheckpoint());
        menu.StartShiftRequested += () =>
        {
            if (File.Exists(_checkpointPath))
                File.Delete(_checkpointPath);
            ShowTable(checkpoint: null, practiceMode: null);
        };
        menu.ContinueShiftRequested += () => ShowTable(LoadCheckpoint(), practiceMode: null);
        menu.TutorialRequested += () => ShowTraining();
        menu.MinigamesRequested += ShowCatalog;
        menu.SettingsRequested += ShowSettings;
        menu.QuitRequested += QuitFromMenu;
        SetScreen(menu);
    }

    private async void QuitFromMenu() => await QuitAfterAudioStops(0);

    private async Task QuitAfterAudioStops(int exitCode)
    {
        SceneTree tree = GetTree();
        // A payout can be queued in the frame that ends the smoke test.
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        _audio.StopPlayback();
        // The mixer uses wall time even when the game runs with --fixed-fps.
        await Task.Delay(100);
        tree.Quit(exitCode);
    }

    private FirstTable ShowTraining() => ShowTable(null, null, training: true);

    private void ShowDetailedRules()
    {
        var reference = new TutorialScreen(ReadJson<TutorialConfig>("res://src/screens/config/tutorial.json"));
        reference.Closed += ShowGuide;
        SetScreen(reference);
    }

    private void ShowGuide()
    {
        var cfg = ReadJson<FirstGameGuideConfig>("res://src/screens/config/first-game-guide.json");
        var guide = new FirstGameGuideScreen(cfg);
        guide.Closed += ShowMainMenu;
        guide.DetailedRulesRequested += ShowDetailedRules;
        SetScreen(guide);
    }

    private void ShowCatalog()
    {
        var entries = ReadJson<List<MinigameCatalogEntry>>("res://src/screens/config/minigames.json");
        var catalog = new MinigameCatalogScreen(entries);
        catalog.MinigameSelected += LaunchFromCatalog;
        catalog.Closed += ShowMainMenu;
        SetScreen(catalog);
    }

    private void ShowSettings()
    {
        var settings = new SettingsScreen(_settingsConfig, _settingsStore, _playerSettings);
        settings.SettingsApplied += ApplySettings;
        settings.Closed += ShowMainMenu;
        SetScreen(settings);
    }

    private FirstTable ShowTable(ShiftCheckpoint? checkpoint, CasinoGameType? practiceMode, bool saveProgress = true,
        bool training = false)
    {
        PackedScene scene = ResourceLoader.Load<PackedScene>("res://src/table/FirstTable.tscn");
        var table = scene.Instantiate<FirstTable>();
        table.ExtendedTiming = _playerSettings.ExtendedTiming;
        table.PracticeTableMode = practiceMode;
        table.IsTraining = training;
        table.ExitToMenuRequested += () =>
        {
            if (practiceMode is not null)
                ShowCatalog();
            else
                ShowMainMenu();
        };
        if (!training && practiceMode is null && saveProgress)
            table.CheckpointSaved += SaveCheckpoint;
        table.SfxRequested += sfx => _audio.PlaySfx(sfx);
        SetScreen(table);

        if (checkpoint is not null)
            table.RestoreCheckpoint(checkpoint);
        else
            // Перша навчальна роздача показує, як рука на 15 може перебрати.
            table.StartNewCampaign(seed: training ? 88 : NextSeed(19));

        return table;
    }

    private void LaunchFromCatalog(string id)
    {
        switch (id)
        {
            case "cards":
                ShowTable(null, CasinoGameType.Blackjack);
                break;
            case "wheel":
                ShowTable(null, CasinoGameType.Roulette);
                break;
            case "dice":
                ShowTable(null, CasinoGameType.Dice);
                break;
            default:
                if (TableExercise.Find(id) is { } exercise)
                    SetScreen(exercise.Open(NextSeed(exercise.PracticeSeed), _playerSettings.ExtendedTiming, _ => ShowCatalog(), _audio.PlaySfx));
                else
                    ShowCatalog();
                break;
        }
    }

    private async void RunScreenCapture()
    {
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
            if (GetViewport().GuiGetHoveredControl() is null)
                GetViewport().NotifyMouseEntered();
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
            await QuitAfterAudioStops(0);
        }
        catch (Exception ex)
        {
            GD.PushError($"CAPTURE FAILED: {ex}");
            await QuitAfterAudioStops(1);
        }
    }

    private async void RunAutomatedSmoke()
    {
        try
        {
            GD.Print("SMOKE: Starting end-to-end Godot verification...");

            ShowMainMenu();
            if (DisplayServer.GetName() == "headless")
                GetViewport().NotifyMouseEntered();
            if (Controls<Button>(_screenHost.GetChild<Control>(0))
                .Any(button => button.IsVisibleInTree() && button.Text == "Як грати"))
                throw new InvalidOperationException("The main menu still shows the removed guide entry.");
            GD.Print("SMOKE: PASS Main menu has no separate guide entry");

            ShowTraining();
            GD.Print("SMOKE: PASS Training opens a playable shift");

            ShowGuide();
            GD.Print("SMOKE: PASS FirstGameGuideScreen");

            ShowCatalog();
            GD.Print("SMOKE: PASS MinigameCatalogScreen");

            ShowSettings();
            GD.Print("SMOKE: PASS SettingsScreen");

            foreach (MinigameCatalogEntry entry in ReadJson<MinigameCatalogEntry[]>("res://src/screens/config/minigames.json"))
            {
                LaunchFromCatalog(entry.Id);
                if (_screenHost.GetChild(0) is MinigameCatalogScreen)
                    throw new InvalidOperationException($"No practice opening was registered for {entry.Id}.");
                GD.Print($"SMOKE: PASS Catalog practice '{entry.Id}'");
            }

            // Play through all 3 shifts (rotating Blackjack, Roulette, Dice)
            FirstTable table = ShowTable(null, null);
            var seenGames = new HashSet<CasinoGameType>();
            int safety = 0;
            for (int expectedShift = 0; expectedShift < 3; expectedShift++)
            {
                if (table.CurrentShiftIndex != expectedShift)
                    throw new InvalidOperationException($"Expected shift {expectedShift}, got {table.CurrentShiftIndex}.");

                while (!table.IsShiftFinished && safety++ < 400)
                {
                    seenGames.Add(table.ActiveGame);
                    table.Advance();
                    if (table.HasNode("ShiftInterlude"))
                        throw new InvalidOperationException("An honest round unexpectedly opened a minigame.");
                }
                if (!table.IsShiftFinished)
                    throw new InvalidOperationException($"Shift {expectedShift} did not finish within step limit.");
                GD.Print($"SMOKE: PASS Shift {expectedShift + 1}/3 completed ({table.CompletedRounds} rounds)");

                if (expectedShift < 2)
                    table.Advance(); // advance to next shift
            }

            GD.Print("SMOKE: PASS Honest rounds advance without opening trick exercises");

            if (seenGames.Count < 3)
                throw new InvalidOperationException($"Expected all 3 tables (Blackjack, Roulette, Dice), saw only {seenGames.Count}.");
            GD.Print("SMOKE: PASS All 3 tables (Blackjack, Roulette, Dice) played across 3 shifts");

            // Verify checkpoint save & restore
            ShiftCheckpoint? saved = LoadCheckpoint();
            if (saved is null)
                throw new InvalidOperationException("Expected checkpoint to be saved after shift.");
            FirstTable restored = ShowTable(saved, null);
            restored.TogglePause();
            restored.TogglePause();
            GD.Print("SMOKE: PASS Checkpoint restore & pause toggle");

            await CheckPlaytestGuidance();
            await CheckPolishedInputs();

            GD.Print("SMOKE: ALL CHECKS PASSED");
            await QuitAfterAudioStops(0);
        }
        catch (Exception ex)
        {
            GD.PushError($"SMOKE FAILED: {ex}");
            await QuitAfterAudioStops(1);
        }
    }

    private static T ReadJson<T>(string resPath) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString(resPath), JsonOpts)
        ?? throw new InvalidOperationException($"Failed to read JSON: {resPath}");
}
