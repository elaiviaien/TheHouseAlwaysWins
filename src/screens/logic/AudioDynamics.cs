namespace House.Screens.Logic;

public sealed record AudioDynamicsRules(double DangerHoldSeconds, double DangerMusicGain, double CelebrationGain)
{
    public void Validate()
    {
        if (!double.IsFinite(DangerHoldSeconds) || DangerHoldSeconds <= 0
            || new[] { DangerMusicGain, CelebrationGain }.Any(v => !double.IsFinite(v) || v <= 0 || v > 1))
            throw new ArgumentException("Invalid audio dynamics.");
    }
}

public sealed class AudioDynamics
{
    private readonly AudioDynamicsRules _rules;
    private readonly double _fadeSeconds;
    private double _targetMix;

    public double Mix { get; private set; }
    public double Duck { get; private set; } = 1;
    public double DangerRemaining { get; private set; }
    public bool CriticalActive { get; set; }
    public bool CanCelebrate => !CriticalActive && DangerRemaining <= 0;

    public AudioDynamics(AudioDynamicsRules rules, double fadeSeconds)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        if (!double.IsFinite(fadeSeconds) || fadeSeconds <= 0)
            throw new ArgumentException("Invalid audio envelope.");
        _rules = rules;
        _fadeSeconds = fadeSeconds;
    }

    public void SetMix(double mastery, bool pressure)
    {
        if (!double.IsFinite(mastery) || mastery < 0 || mastery > 1)
            throw new ArgumentOutOfRangeException(nameof(mastery));
        _targetMix = pressure ? 1 : mastery;
    }

    public void SignalDanger() => DangerRemaining = _rules.DangerHoldSeconds;

    public void Tick(double delta, bool paused)
    {
        if (!double.IsFinite(delta) || delta < 0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        if (paused)
            return;

        double dangerTime = CriticalActive ? delta : Math.Min(delta, DangerRemaining);
        if (dangerTime > 0)
            Step(dangerTime, danger: true);
        if (delta > dangerTime)
            Step(delta - dangerTime, danger: false);
        DangerRemaining = Math.Max(0, DangerRemaining - delta);
    }

    private void Step(double delta, bool danger)
    {
        Mix = Toward(Mix, _targetMix, delta / _fadeSeconds);
        double duck = danger ? _rules.DangerMusicGain : 1;
        Duck = Toward(Duck, duck, delta / _fadeSeconds);
    }

    private static double Toward(double value, double target, double step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
}
