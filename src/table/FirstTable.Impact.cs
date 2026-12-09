using Godot;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable
{
    private static readonly int[] FairDieWeights = { 1, 1, 1, 1, 1, 1 };
    private PanelContainer _trickImpact = null!;
    private Label _impactTitle = null!;
    private Label _impactStats = null!;
    private Label _impactDetail = null!;
    private Label _impactCue = null!;
    private ProgressBar _impulseProgress = null!;

    private void BuildTrickImpact()
    {
        _trickImpact = new PanelContainer
        {
            Name = "TrickImpact",
            Position = new Vector2(865, 350),
            Size = new Vector2(360, 240),
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _trickImpact.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af0"), 12));
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 7);
        _impactTitle = NoirTheme.Heading("", 18);
        _impactStats = NoirTheme.Body("", 15, NoirTheme.Cream);
        _impulseProgress = NoirTheme.GaugeBar(new Vector2(0, 8), NoirTheme.Gold);
        _impulseProgress.MouseFilter = MouseFilterEnum.Ignore;
        _impactDetail = NoirTheme.Body("", 15, NoirTheme.Muted);
        _impactCue = NoirTheme.Body("", 16, NoirTheme.Gold);
        content.AddChild(_impactTitle);
        content.AddChild(_impactStats);
        content.AddChild(_impulseProgress);
        content.AddChild(_impactDetail);
        content.AddChild(_impactCue);
        _trickImpact.AddChild(content);
        _stage.AddChild(_trickImpact);
    }

    private void UpdateMagnetImpact(WheelManipulation gesture)
    {
        WheelInputRules rules = _wheelRules!;
        int maximumStrength = rules.DoseThresholds.Length;
        double maximumDose = rules.DoseThresholds[^1];
        double remainingDose = Math.Max(0, maximumDose - gesture.Dose);
        double chargeForMaximum = remainingDose * rules.MagnetDrain;
        int chargeNeeded = (int)Math.Ceiling(chargeForMaximum * 100);
        bool exposed = gesture.PeakHeat >= rules.ExposureHeat;

        _impactTitle.Text = $"Сила магніту {gesture.Strength}/{maximumStrength}";
        _impactStats.Text = $"Заряд {gesture.Charge:P0} · Нагрів {gesture.Heat:P0} · Ліміт {rules.ExposureHeat:P0}";
        _impulseProgress.Show();
        _impulseProgress.MaxValue = maximumDose;
        _impulseProgress.Value = gesture.Dose;
        _impactDetail.Visible = _impactCue.Visible = ShowGuidance;
        if (exposed)
            _impactStats.Text += ShowGuidance ? "\nПерегрів помітили. Підозра зросте, удача впаде." : "\nПерегрів";
        if (!ShowGuidance)
        {
            if (gesture.Result is not null)
                _impactStats.Text += "\nЧас імпульсу вичерпано";
            return;
        }

        _impactDetail.Text = remainingDose > 0
            ? $"До {maximumStrength}/{maximumStrength}: ще {Math.Max(0.01, remainingDose):0.00} с у золотій дузі (~{chargeNeeded}% заряду)."
            : $"Набрано {maximumDose:0.00} с у золотій дузі.";
        _impactDetail.Text += "\nВідпускайте поза дугою: заряд зберігається, магніт охолоджується.";
        double timeLeft = Math.Max(0, rules.DurationSeconds - gesture.Elapsed);
        double singlePassDose = 2 * gesture.ContactHalfWidth * rules.PeriodSeconds;
        bool onePass = maximumDose <= singlePassDose;
        bool nearOverheat = !exposed && gesture.Heat > 0 &&
            gesture.Heat + rules.MagnetHeat * Math.Min(remainingDose, 0.12) >= rules.ExposureHeat;
        string next = !_magnetQualified
            ? onePass ? "Підготуйте магніт. Одного проходу дуги може вистачити."
                : "Підготуйте магніт. Накопичуйте силу за кілька проходів."
            : remainingDose == 0 ? "Максимум. Відпустіть магніт і крутіть колесо."
            : gesture.Result is not null ? "Час вичерпано. Крутіть колесо."
            : gesture.Charge <= 0 ? "Заряд вичерпано. Крутіть колесо."
            : gesture.Charge < chargeForMaximum ? "Заряду вже замало для максимуму."
            : nearOverheat
                ? "Відпустіть і дайте магніту охолонути."
            : gesture.Contact ? "Мітка в дузі. Тримайте магніт."
            : _magnetHeld ? "Поза дугою. Відпустіть магніт."
            : "Зачекайте, поки мітка ввійде в дугу.";
        _impactCue.Text = _magnetQualified && remainingDose > 0 && gesture.Result is null
            ? $"{next} · {timeLeft:0.0} с" : next;
        _impactCue.AddThemeColorOverride("font_color", exposed ? NoirTheme.Danger
            : _magnetQualified && remainingDose > 0 && gesture.Contact && gesture.Result is null
                && gesture.Charge >= chargeForMaximum && !nearOverheat
                ? new Color("82e2b0") : NoirTheme.Gold);
    }

    private void UpdateDiceImpact()
    {
        var preview = _dicePlanner!.Preview(_dieOrientation, quality: 100);
        bool hasPass = _diceSeatBets.Any(entry => !entry.Bet.DoubleBet);
        bool hasDouble = _diceSeatBets.Any(entry => entry.Bet.DoubleBet);
        _impulseProgress.Hide();
        _impactTitle.Text = "Звичайний кидок → точний відскок";
        _impactStats.Text = $"Грань {preview.TargetFace} на першому кубику: {1m / 6:P0} → {preview.TargetFaceProbability:P0}.";
        _impactCue.AddThemeColorOverride("font_color", NoirTheme.Gold);

        if (hasPass)
        {
            var fair = DiceTableOdds.PayoutChances(doubles: false, FairDieWeights);
            var aimed = DiceTableOdds.PayoutChances(doubles: false, preview.FaceWeights);
            _impactDetail.Text = $"«Прохід»\nГість виграє: {fair.GuestWins:P0} → {aimed.GuestWins:P0}\n" +
                $"Казино забирає ставку: {fair.HouseKeeps:P0} → {aimed.HouseKeeps:P0}";
            int[] losingFaces = Enumerable.Range(1, 6)
                .Where(second => preview.TargetFace + second is 2 or 3 or 12).ToArray();
            _impactCue.Text = losingFaces.Length == 0
                ? $"З першою гранню {preview.TargetFace} казино не забере ставку «Прохід» за жодної другої грані."
                : $"З першою гранню {preview.TargetFace} казино забере «Прохід», якщо на другому випаде {string.Join(" або ", losingFaces)}.";
        }
        else
        {
            _impactDetail.Text = "";
            _impactCue.Text = "Другий кубик випадковий. Лише одна з шести його граней збігається з першим.";
        }

        if (hasDouble)
        {
            var doubles = DiceTableOdds.PayoutChances(doubles: true, preview.FaceWeights);
            string line = $"«Дубль»: шанс гостя {doubles.GuestWins:P0} за будь-якого бортика.";
            _impactDetail.Text += (hasPass ? "\n" : "") + line;
        }
    }
}
