using System.Text.Json;
using Godot;
using House.Core;
using House.Screens.Logic;
using House.Table;
using House.Table.Logic;

namespace House.Screens;

public partial class GameRoot : Control
{
    private static readonly PackedScene MainMenuScene = GD.Load<PackedScene>("res://src/screens/MainMenuScreen.tscn");
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private AudioController _audio = null!;
    private Control _screenHost = null!;
    private SettingsConfig _settingsConfig = null!;
    private SettingsStore _settingsStore = null!;
    private PlayerSettings _playerSettings = null!;
    private string _checkpointPath = "";
    private bool _verificationMode = false;

    private int NextSeed(int fixedSeed) => _verificationMode ? fixedSeed : Random.Shared.Next();

    public override void _Ready()
    {
        _audio = GetNode<AudioController>("Audio");
        _screenHost = GetNode<Control>("ScreenHost");

        _settingsConfig = ReadJson<SettingsConfig>("res://src/screens/config/settings.json");
        _settingsConfig.Validate();

        string userDir = ProjectSettings.GlobalizePath("user://");
        StartVerification(ref userDir);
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

        if (!_verificationMode)
            ShowMainMenu();
    }

    partial void StartVerification(ref string userDir);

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
        var checkpoint = ShiftCheckpointStore.Deserialize(File.ReadAllText(_checkpointPath));
        var shift = ReadJson<ShiftProgressionConfig>("res://src/core/config/shifts.json").ForShift(checkpoint.ShiftIndex);
        int maximum = ReadJson<House.Risk.RiskSettings>("res://src/risk/config/first-shift.json").Maximum;
        var recovery = ReadJson<House.Risk.ShiftRiskBalance>("res://src/risk/config/shift-balance.json").Recovery;
        if (checkpoint.CleanRoundStreak >= recovery.CleanRoundsForRelief ||
            checkpoint.BossAnger > maximum || checkpoint.CrowdSuspicion > maximum ||
            checkpoint.CompletedRounds > shift.RoundLimit ||
            (checkpoint.GuestLuck is { } guests && guests.Length != shift.GuestCount))
            throw new InvalidOperationException("Checkpoint does not match the shift configuration.");
        return checkpoint;
    }

    private void SaveCheckpoint(ShiftCheckpoint cp)
    {
        byte[] contents = System.Text.Encoding.UTF8.GetBytes(ShiftCheckpointStore.Serialize(cp));
        Directory.CreateDirectory(Path.GetDirectoryName(_checkpointPath)!);
        string temporaryPath = $"{_checkpointPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None))
            {
                output.Write(contents);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, _checkpointPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private void TrySaveCheckpoint(ShiftCheckpoint checkpoint)
    {
        try
        {
            SaveCheckpoint(checkpoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowCheckpointError("Не вдалося зберегти зміну. Гру можна продовжити.");
        }
    }

    private void ShowMainMenu()
    {
        var menu = MainMenuScene.Instantiate<MainMenuScreen>();
        menu.HasCheckpoint = HasCheckpoint();
        menu.StartShiftRequested += () =>
        {
            try
            {
                if (menu.HasCheckpoint)
                    File.Delete(_checkpointPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowCheckpointError("Не вдалося видалити попереднє збереження. Нову зміну не розпочато.");
                return;
            }
            ShowTable(checkpoint: null, practiceMode: null);
        };
        menu.ContinueShiftRequested += ContinueCampaign;
        menu.TutorialRequested += () => ShowTraining();
        menu.MinigamesRequested += ShowCatalog;
        menu.SettingsRequested += ShowSettings;
        menu.QuitRequested += QuitFromMenu;
        SetScreen(menu);
    }

    private void ContinueCampaign()
    {
        ShiftCheckpoint? checkpoint;
        try
        {
            checkpoint = LoadCheckpoint();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or InvalidOperationException)
        {
            ShowCheckpointError("Не вдалося прочитати контрольну точку. Файл збереження залишився на місці.");
            return;
        }

        if (checkpoint is null)
        {
            ShowMainMenu();
            ShowCheckpointError("Контрольна точка відсутня.");
            return;
        }

        ShowTable(checkpoint, practiceMode: null);
    }

    private void ShowCheckpointError(string message)
    {
        var dialog = GetNode<AcceptDialog>("CheckpointError");
        dialog.DialogText = message;
        dialog.PopupCentered();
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
        guide.Closed += ShowCatalog;
        guide.DetailedRulesRequested += ShowDetailedRules;
        SetScreen(guide);
    }

    private void ShowCatalog()
    {
        var entries = ReadJson<List<MinigameCatalogEntry>>("res://src/screens/config/minigames.json");
        var catalog = GD.Load<PackedScene>("res://src/screens/MinigameCatalogScreen.tscn").Instantiate<MinigameCatalogScreen>();
        catalog.Configure(entries);
        catalog.MinigameSelected += LaunchFromCatalog;
        catalog.GuideRequested += ShowGuide;
        catalog.Closed += ShowMainMenu;
        SetScreen(catalog);
    }

    private void ShowSettings()
    {
        var settings = GD.Load<PackedScene>("res://src/screens/SettingsScreen.tscn").Instantiate<SettingsScreen>();
        settings.Configure(_settingsConfig, _settingsStore, _playerSettings);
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
            table.CheckpointSaved += TrySaveCheckpoint;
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

    private static T ReadJson<T>(string resPath) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString(resPath), JsonOpts)
        ?? throw new InvalidOperationException($"Failed to read JSON: {resPath}");
}
