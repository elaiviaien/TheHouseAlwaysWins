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
    private DirectoryInfo? _testProfile;

    partial void StartVerification(ref string userDir)
    {
        bool smoke = OS.GetCmdlineUserArgs().Contains("--smoke-test")
            || OS.GetCmdlineArgs().Contains("--smoke-test")
            || System.Environment.GetEnvironmentVariable("HOUSE_SMOKE_TEST") == "1";

        bool capture = OS.GetCmdlineUserArgs().Contains("--capture-screens")
            || OS.GetCmdlineArgs().Contains("--capture-screens")
            || System.Environment.GetEnvironmentVariable("HOUSE_CAPTURE_SCREENS") == "1";

        _verificationMode = capture || smoke;
        if (!_verificationMode)
            return;

        _testProfile = Directory.CreateTempSubdirectory("house-check-");
        userDir = _testProfile.FullName;
        CallDeferred(capture ? nameof(RunScreenCapture) : nameof(RunAutomatedSmoke));
    }

    private void RemoveTestProfile()
    {
        if (_testProfile is null)
            return;
        try
        {
            File.Delete(Path.Combine(_testProfile.FullName, "checkpoint.json"));
            File.Delete(Path.Combine(_testProfile.FullName, "settings.json"));
            _testProfile.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not clean up the temporary profile: {ex.Message}");
        }
    }

    private async void RunAutomatedSmoke()
    {
        int exitCode = 1;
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

            ShowMainMenu();
            ButtonControl(_screenHost.GetChild<Control>(0), "Мініігри").EmitSignal(Button.SignalName.Pressed);
            var catalog = _screenHost.GetChild<MinigameCatalogScreen>(0);
            var search = catalog.GetNode<LineEdit>("%Search");
            search.EmitSignal(LineEdit.SignalName.TextChanged, "   РУЛЕТКА   ");
            var results = catalog.GetNode<VBoxContainer>("%Entries");
            if (!HasText(results, title => title == "Рулетка") || HasText(results, title => title == "Блекджек"))
                throw new InvalidOperationException("Catalog search did not trim or filter the query.");
            search.EmitSignal(LineEdit.SignalName.TextChanged, "");
            if (!HasText(results, title => title == "Блекджек"))
                throw new InvalidOperationException("Clearing the search did not restore the catalog.");
            ButtonControl(catalog, "Посібник").EmitSignal(Button.SignalName.Pressed);
            var guide = _screenHost.GetChild<FirstGameGuideScreen>(0);
            ButtonControl(guide, "Докладні правила").EmitSignal(Button.SignalName.Pressed);
            var rules = _screenHost.GetChild<TutorialScreen>(0);
            ButtonControl(rules, "До посібника").EmitSignal(Button.SignalName.Pressed);
            guide = _screenHost.GetChild<FirstGameGuideScreen>(0);
            ButtonControl(guide, "До каталогу").EmitSignal(Button.SignalName.Pressed);
            if (_screenHost.GetChild(0) is not MinigameCatalogScreen)
                throw new InvalidOperationException("The guide did not return to the catalog.");
            GD.Print("SMOKE: PASS Catalog opens the guide and detailed rules, then returns");

            CheckSettings(_testProfile!.FullName);

            foreach (MinigameCatalogEntry entry in ReadJson<MinigameCatalogEntry[]>("res://src/screens/config/minigames.json"))
            {
                LaunchFromCatalog(entry.Id);
                if (_screenHost.GetChild(0) is MinigameCatalogScreen)
                    throw new InvalidOperationException($"No practice opening was registered for {entry.Id}.");
                GD.Print($"SMOKE: PASS Catalog practice '{entry.Id}'");
            }

            CheckUnreadableCheckpoint("{");
            CheckUnreadableCheckpoint("{}");
            var invalidShift = new ShiftCheckpoint(int.MaxValue, 1, 0, 0, 0, 50, 50, 0, 0);
            CheckUnreadableCheckpoint(ShiftCheckpointStore.Serialize(invalidShift));

            // Play through all 3 shifts (rotating Blackjack, Roulette, Dice)
            ShowMainMenu();
            ButtonControl(_screenHost.GetChild<Control>(0), "Нова зміна").EmitSignal(Button.SignalName.Pressed);
            FirstTable table = _screenHost.GetChild<FirstTable>(0);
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
            ShowMainMenu();
            ButtonControl(_screenHost.GetChild<Control>(0), "Продовжити зміну").EmitSignal(Button.SignalName.Pressed);
            FirstTable restored = _screenHost.GetChild<FirstTable>(0);
            if (restored.CurrentShiftIndex != saved.ShiftIndex || restored.CompletedRounds != saved.CompletedRounds)
                throw new InvalidOperationException("Continue did not restore the saved shift and round.");
            restored.TogglePause();
            restored.TogglePause();
            GD.Print("SMOKE: PASS Checkpoint restore & pause toggle");

            await CheckPlaytestGuidance();
            await CheckPolishedInputs();

            GD.Print("SMOKE: ALL CHECKS PASSED");
            exitCode = 0;
        }
        catch (Exception ex)
        {
            GD.PushError($"SMOKE FAILED: {ex}");
        }
        finally
        {
            RemoveTestProfile();
            await QuitAfterAudioStops(exitCode);
        }
    }

    private void CheckSettings(string profile)
    {
        string path = Path.Combine(profile, "settings.json");
        var store = new SettingsStore(path);
        var settings = GD.Load<PackedScene>("res://src/screens/SettingsScreen.tscn").Instantiate<SettingsScreen>();
        settings.Configure(_settingsConfig, store, _settingsConfig.FreshDefaults());
        SetScreen(settings);
        try
        {
            var toggle = settings.GetNode<CheckButton>("%Timing");
            toggle.ButtonPressed = !toggle.ButtonPressed;
            settings.GetNode<HSlider>("%Music").Value = 0.4;
            var saved = store.Load(_settingsConfig);
            if (saved is null || saved.ExtendedTiming != toggle.ButtonPressed || Math.Abs(saved.MusicVolume - 0.4) > 0.001)
                throw new InvalidOperationException("The settings scene failed to save timing and volume.");

            // A directory in place of the settings file makes the next rename fail on every platform.
            File.Delete(path);
            Directory.CreateDirectory(path);
            toggle.ButtonPressed = !toggle.ButtonPressed;
            if (!HasText(settings, text => text.StartsWith("Не вдалося зберегти")))
                throw new InvalidOperationException("The settings scene did not report the write failure.");
            Directory.Delete(path);
            toggle.ButtonPressed = !toggle.ButtonPressed;
            if (!File.Exists(path) || HasText(settings, text => text.StartsWith("Не вдалося зберегти")))
                throw new InvalidOperationException("The settings scene did not recover after retry.");
            GD.Print("SMOKE: PASS Settings persist timing and volume, report write failures and recover");
        }
        finally
        {
            if (Directory.Exists(path))
                Directory.Delete(path);
            else
                File.Delete(path);
        }
    }

    private void CheckUnreadableCheckpoint(string partialJson)
    {
        File.WriteAllText(_checkpointPath, partialJson);
        ShowMainMenu();
        var menu = _screenHost.GetChild<MainMenuScreen>(0);
        ButtonControl(menu, "Продовжити зміну").EmitSignal(Button.SignalName.Pressed);
        var dialog = GetNode<AcceptDialog>("CheckpointError");
        if (!dialog.Visible || _screenHost.GetChild(0) != menu || File.ReadAllText(_checkpointPath) != partialJson)
            throw new InvalidOperationException("An unreadable checkpoint must stay intact and show an error in the menu.");
        dialog.Hide();
        File.Delete(_checkpointPath);
        GD.Print("SMOKE: PASS An unreadable checkpoint stays intact and shows a recovery dialog");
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
