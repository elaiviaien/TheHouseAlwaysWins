namespace House.Table.Logic;

public sealed record DiceInputRules(double ChargeSeconds, double MinimumPower, double[] IdealPowers,
    double PowerTolerance, double AssistedToleranceMultiplier, double ExposurePower)
{
    public void Validate()
    {
        if (!double.IsFinite(ChargeSeconds) || ChargeSeconds <= 0 || !double.IsFinite(MinimumPower) || MinimumPower is <= 0 or >= 1
            || IdealPowers is null || IdealPowers.Length != 3 || IdealPowers.Any(value => !double.IsFinite(value) || value <= MinimumPower || value >= 1)
            || !double.IsFinite(PowerTolerance) || PowerTolerance <= 0 || !double.IsFinite(AssistedToleranceMultiplier) || AssistedToleranceMultiplier < 1
            || !double.IsFinite(ExposurePower) || ExposurePower <= MinimumPower || ExposurePower > 1)
            throw new InvalidDataException("Invalid physical dice throw rules.");
    }
}
public sealed record DiceThrowResult(bool Thrown, int Rim, double Power, int Quality, bool Exposed);
public sealed class DiceThrowControl
{
    private readonly DiceInputRules _rules;
    private readonly bool _assisted;
    public int Rim { get; }
    public double Power { get; private set; }
    public DiceThrowResult? Result { get; private set; }
    public double IdealPower => _rules.IdealPowers[Rim];
    public int Quality => (int)Math.Round(Math.Clamp(1 - Math.Abs(Power - IdealPower)
        / (_rules.PowerTolerance * (_assisted ? _rules.AssistedToleranceMultiplier : 1)), 0, 1) * 100);
    public DiceThrowControl(DiceInputRules rules, int rim, bool assisted)
    {
        rules.Validate(); if (rim is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(rim));
        _rules = rules with { IdealPowers = rules.IdealPowers.ToArray() }; Rim = rim; _assisted = assisted;
    }
    public void Tick(double delta, bool held, bool paused)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (paused || !held || Result is not null) return;
        Power = Math.Min(1, Power + delta / _rules.ChargeSeconds);
        if (Power == 1) Release();
    }
    public DiceThrowResult Release() => Result ??= new(Power >= _rules.MinimumPower, Rim, Power, Quality, Power >= _rules.ExposurePower);
}
