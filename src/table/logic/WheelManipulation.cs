using House.Core;

namespace House.Table.Logic;

public enum WheelTool { Magnet, Pedal }
public sealed record WheelInputRules(double PeriodSeconds, double DurationSeconds, double ContactWidth,
    double MagnetDrain, double PedalDrain, double MagnetHeat, double PedalHeat, double Cooling,
    double PedalSpeed, double[] DoseThresholds, double ExposureHeat, double AssistedContactMultiplier)
{
    public void Validate()
    {
        double[] positive = { PeriodSeconds, DurationSeconds, ContactWidth, MagnetDrain, PedalDrain,
            MagnetHeat, PedalHeat, Cooling, PedalSpeed, ExposureHeat, AssistedContactMultiplier };
        if (positive.Any(value => !double.IsFinite(value) || value <= 0) || ContactWidth >= .5 || PedalSpeed > 1
            || DoseThresholds is null || DoseThresholds.Length == 0 || DoseThresholds.Any(value => !double.IsFinite(value) || value <= 0)
            || !DoseThresholds.SequenceEqual(DoseThresholds.Order()) || AssistedContactMultiplier < 1)
            throw new InvalidDataException("Invalid wheel input resources.");
    }
}
public sealed record WheelGestureResult(int Strength, double Dose, double Charge, double PeakHeat, bool Exposed);
public sealed class WheelManipulation
{
    private readonly WheelInputRules _rules;
    private readonly double _target;
    private readonly double _contact;
    public WheelTool Tool { get; }
    public double Phase { get; private set; }
    public double Elapsed { get; private set; }
    public double Charge { get; private set; } = 1;
    public double Heat { get; private set; }
    public double PeakHeat { get; private set; }
    public double Dose { get; private set; }
    public double ContactHalfWidth => _contact;
    public WheelGestureResult? Result { get; private set; }
    public bool Contact => Distance(Phase, _target) <= _contact;
    public int Strength => _rules.DoseThresholds.Count(threshold => Dose >= threshold);
    public WheelManipulation(WheelInputRules rules, WheelTool tool, int targetIndex, int radius, bool assisted)
    {
        rules.Validate();
        if (!Enum.IsDefined(tool) || targetIndex is < 0 or > 36 || radius is < 0 or > 18) throw new ArgumentOutOfRangeException(nameof(targetIndex));
        _rules = rules with { DoseThresholds = rules.DoseThresholds.ToArray() }; Tool = tool;
        _target = (double)targetIndex / 37;
        _contact = Math.Min(.49, (rules.ContactWidth + (double)radius / 37) * (assisted ? rules.AssistedContactMultiplier : 1));
    }
    public void Tick(double delta, bool held, bool paused)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (paused || Result is not null) return;
        // Фіксовані малі кроки не дозволяють стрибку кадру перескочити нагрів або прохід сектора.
        double remaining = Math.Min(delta, _rules.DurationSeconds - Elapsed);
        while (remaining > 0)
        {
            double step = Math.Min(remaining, _rules.PeriodSeconds / 1000); remaining -= step;
            bool powered = held && Charge > 0 && Heat < 1;
            if (powered)
            {
                double drain = Tool == WheelTool.Magnet ? _rules.MagnetDrain : _rules.PedalDrain;
                double poweredTime = Math.Min(step, Charge / drain);
                Charge = Math.Max(0, Charge - poweredTime * drain);
                Heat = Math.Min(1, Heat + poweredTime * (Tool == WheelTool.Magnet ? _rules.MagnetHeat : _rules.PedalHeat));
                if (Contact) Dose += poweredTime;
            }
            else Heat = Math.Max(0, Heat - step * _rules.Cooling);
            PeakHeat = Math.Max(PeakHeat, Heat);
            double speed = powered && Tool == WheelTool.Pedal ? _rules.PedalSpeed : 1;
            Phase = (Phase + step * speed / _rules.PeriodSeconds) % 1; Elapsed += step;
        }
        if (Elapsed >= _rules.DurationSeconds - 1e-8) Finish();
    }
    public WheelGestureResult Finish() => Result ??= new(Strength, Dose, Charge, PeakHeat, PeakHeat >= _rules.ExposureHeat);
    public static double Distance(double first, double second)
    { double distance = Math.Abs(first - second); return Math.Min(distance, 1 - distance); }
}
