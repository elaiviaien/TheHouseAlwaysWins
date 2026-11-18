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
}
