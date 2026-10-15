namespace House.Table.Logic;

public sealed record TimingConfig(double PeekHold, double PeekReveal, double SwapDuration,
    double QuietStart, double QuietEnd, double RepeatNarrowing, double MinimumWindow,
    double ExtendedBonus, double MirrorBonus, double GlovesBonus)
{
    public void Validate()
    {
        double[] values = { PeekHold, PeekReveal, SwapDuration, QuietStart, QuietEnd,
            RepeatNarrowing, MinimumWindow, ExtendedBonus, MirrorBonus, GlovesBonus };
        if (values.Any(value => !double.IsFinite(value) || value < 0)
            || PeekHold <= 0 || PeekReveal <= 0 || SwapDuration <= 0
            || QuietStart >= QuietEnd || QuietEnd > 1
            || MinimumWindow <= 0 || MinimumWindow > QuietEnd - QuietStart)
        {
            throw new ArgumentException("Timing values must be finite, positive and ordered.");
        }
    }

    public QuietWindow WindowFor(int repetitions, bool extended, bool gloves)
    {
        if (repetitions < 0) throw new ArgumentOutOfRangeException(nameof(repetitions));
        double width = Math.Max(MinimumWindow, QuietEnd - QuietStart - repetitions * RepeatNarrowing);
        width += (extended ? ExtendedBonus : 0) + (gloves ? GlovesBonus : 0);
        double middle = (QuietStart + QuietEnd) / 2;
        return new QuietWindow(Math.Max(0, middle - width / 2), Math.Min(1, middle + width / 2));
    }
}

public sealed record QuietWindow(double Start, double End)
{
    public bool Contains(double position) => double.IsFinite(position) && position >= Start && position <= End;
}
