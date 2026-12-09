using House.Core;

namespace House.Table.Logic;

public enum MicroInput { Timing, Hold, Sequence, Memory, Track, Search, Trace, Pressure, Focus, Aim }
public readonly record struct SleightPoint(double X, double Y);
public readonly record struct CardExchange(int First, int Second);

public sealed record SleightRules(double ResultSeconds, double BoldWindowMultiplier, int BoldRewardMultiplier,
    int MaximumDifficulty, double DifficultyWindowPenalty, int TimingHits, double SweepSeconds, int TrackSwaps,
    double SwapSeconds, double WarningSeconds, double ExposureLimit, double PressureRise, double PressureFall,
    double HeatRise, double HeatFall, double SettleSeconds, double FocusSpeed, double FocusRadius,
    double FocusTargetSpeed, double TraceRadius, double TraceDwell, double RhythmLead, double RhythmSpacing,
    double RhythmJitter, double PerfectThreshold, int[] Denominations, int TraceNodes, double TraceAspect, double TraceSeconds)
{
    public void Validate()
    {
        double[] positive = { ResultSeconds, BoldWindowMultiplier, SweepSeconds, SwapSeconds, WarningSeconds,
            ExposureLimit, PressureRise, PressureFall, HeatRise, HeatFall, SettleSeconds, FocusSpeed, FocusRadius, TraceAspect, TraceSeconds,
            FocusTargetSpeed, TraceRadius, TraceDwell, RhythmLead, RhythmSpacing, RhythmJitter, PerfectThreshold };
        if (positive.Any(value => !double.IsFinite(value) || value <= 0)
            || BoldWindowMultiplier > 1 || PerfectThreshold > 1 || FocusRadius >= .5 || TraceRadius >= .5
            || !double.IsFinite(DifficultyWindowPenalty) || DifficultyWindowPenalty < 0
            || MaximumDifficulty < 0 || MaximumDifficulty * DifficultyWindowPenalty >= 1
            || BoldRewardMultiplier < 1 || TimingHits < 1 || TrackSwaps < 1 || RhythmJitter >= RhythmSpacing || TraceNodes is < 3 or > 8 || TraceSeconds > 30
            || Denominations is not { Length: 4 } || Denominations.Any(value => value <= 0) || Denominations.Distinct().Count() != 4)
            throw new ArgumentException("Invalid sleight rules.");
    }
}

public sealed record MicroChallengeConfig(double Duration, double PreviewSeconds, double Window,
    double HoldSeconds, double GazePeriod, double GazeSafeSeconds, int SequenceLength, SleightRules Depth, bool ForgivingTrace = false)
{
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Depth); Depth.Validate();
        if (new[] { Duration, PreviewSeconds, Window, HoldSeconds, GazePeriod, GazeSafeSeconds }
            .Any(value => !double.IsFinite(value) || value <= 0)
            || Duration < 2 || Duration > 6 || PreviewSeconds >= Duration || Window >= 1
            || GazeSafeSeconds >= GazePeriod || Depth.WarningSeconds >= GazeSafeSeconds
            || HoldSeconds >= Duration || SequenceLength is < 1 or > 4
            || PreviewSeconds + (Depth.TrackSwaps + Depth.MaximumDifficulty + 1) * Depth.SwapSeconds >= Duration
            || Depth.RhythmLead + (SequenceLength - 1) * (Depth.RhythmSpacing + Depth.RhythmJitter) + Window >= Duration)
            throw new ArgumentException("Invalid microgame configuration.");
    }
}

public sealed class MicroChallenge
{
    private readonly MicroChallengeConfig _config;
    private readonly int[] _sequence;
    private readonly double[] _beats;
    private readonly double[] _targets;
    private readonly CardExchange[] _exchanges;
    private readonly int[] _amounts;
    private readonly int _changedAmount;
    private readonly bool[] _directions = new bool[4];
    private double _held;
    private double _stable;
    private bool _traceResume;
    private double _precision = 1;
    private int _samples;
    private readonly int _targetCard;
    public MicroInput Input { get; }
    public SleightRules Rules => _config.Depth;
    public bool Bold { get; }
    public int Difficulty { get; }
    public bool Flash { get; }
    public double Elapsed { get; private set; }
    public int Step { get; private set; }
    public bool Finished { get; private set; }
    public bool Success { get; private set; }
    public string Reason { get; private set; } = "";
    public bool Holding { get; set; }
    public double Exposure { get; private set; }
    public double Heat { get; private set; }
    public double Pressure { get; private set; }
    public double LockedAngle { get; private set; }
    public SleightPoint Cursor { get; private set; } = new(.15, .65);
    public int ChangedStack { get; }
    public double ObserveSeconds => _config.PreviewSeconds * (Bold ? Rules.BoldWindowMultiplier : 1) * (1 - Difficulty * Rules.DifficultyWindowPenalty);
    public double GazePeriod => _config.GazePeriod * (Bold ? Rules.BoldWindowMultiplier : 1) * (1 - Difficulty * Rules.DifficultyWindowPenalty);
    private double SafeSeconds => _config.GazeSafeSeconds * GazePeriod / _config.GazePeriod;
    private double Duration => Input == MicroInput.Trace ? Rules.TraceSeconds : _config.Duration;
    public double Remaining => Math.Max(0, Duration - Elapsed);
    public double TraceDwellProgress => Math.Clamp(_stable / Rules.TraceDwell, 0, 1);
    public int RequiredHits => Rules.TimingHits + Difficulty;
    public double Window => _config.Window * (1 - Difficulty * Rules.DifficultyWindowPenalty) * (Bold ? Rules.BoldWindowMultiplier : 1);
    public double Target => _targets[Math.Min(Step, _targets.Length - 1)];
    public double Position => (Elapsed % Rules.SweepSeconds) / Rules.SweepSeconds;
    public double BeatAt(int index) => _beats[index];
    public double NextBeat => _beats[Math.Min(Step, _beats.Length - 1)];
    public bool RhythmReady => Math.Abs(Elapsed - NextBeat) <= Window / 2;
    private readonly List<int> _memoryAnswer = new();
    public IReadOnlyList<int> Sequence => Array.AsReadOnly(_sequence);
    public IReadOnlyList<int> MemoryAnswer => _memoryAnswer.AsReadOnly();
    public bool MemoryReady => Input == MicroInput.Memory && Step == _sequence.Length;
    public IReadOnlyList<int> OriginalAmounts => Array.AsReadOnly(_amounts);
    public IReadOnlyList<int> Denominations => Array.AsReadOnly(Rules.Denominations);
    public bool TrackReady => Elapsed + 1e-9 >= ObserveSeconds + (Flash ? 0 : _exchanges.Length * Rules.SwapSeconds);
    public bool FacesVisible => Elapsed + 1e-9 < ObserveSeconds;
    public bool Preview => Input switch
    {
        MicroInput.Memory or MicroInput.Search => FacesVisible,
        MicroInput.Track => !TrackReady,
        _ => false
    };
    public int SwapIndex => Math.Clamp((int)((Elapsed - ObserveSeconds + 1e-9) / Rules.SwapSeconds), 0, _exchanges.Length);
    public double SwapFraction => Math.Clamp((Elapsed - ObserveSeconds) / Rules.SwapSeconds - SwapIndex, 0, 1);
    public CardExchange? ActiveExchange => !Flash && !FacesVisible && SwapIndex < _exchanges.Length ? _exchanges[SwapIndex] : null;
    public double GazePhase => Elapsed % GazePeriod;
    public bool SafeGaze => GazePhase < SafeSeconds;
    public bool GazeWarning => SafeGaze && GazePhase >= SafeSeconds - Rules.WarningSeconds * GazePeriod / _config.GazePeriod;
    public double Quality => Math.Clamp(_precision, 0, 1);
    public bool Perfect => Success && Quality >= Rules.PerfectThreshold;
    public int RewardMultiplier => Bold && Success ? Rules.BoldRewardMultiplier : 1;
    public SleightPoint FocusCenter => new(.5 + .28 * Math.Sin(Elapsed * Rules.FocusTargetSpeed),
        .5 + .22 * Math.Sin(Elapsed * Rules.FocusTargetSpeed * .7));
    public double FocusRadius => Rules.FocusRadius * (Bold ? Rules.BoldWindowMultiplier : 1);
    public double TraceRadius => Rules.TraceRadius * (Bold ? Rules.BoldWindowMultiplier : 1);
    public IReadOnlyList<SleightPoint> TracePoints { get; }
    public double Progress => Input switch
    {
        MicroInput.Hold or MicroInput.Focus => Math.Min(1, _held / _config.HoldSeconds),
        MicroInput.Pressure => Math.Min(1, _stable / Rules.SettleSeconds),
        MicroInput.Trace => (double)Step / TracePoints.Count,
        MicroInput.Search or MicroInput.Aim => Step / 2.0,
        MicroInput.Timing => (double)Step / RequiredHits,
        MicroInput.Track => TrackReady ? 1 : Elapsed / (ObserveSeconds + _exchanges.Length * Rules.SwapSeconds),
        _ => (double)Step / _sequence.Length
    };

    public MicroChallenge(MicroInput input, MicroChallengeConfig config, IRandom random, int difficulty = 0, bool bold = false, bool flash = false)
    {
        ArgumentNullException.ThrowIfNull(config); config.Validate();
        ArgumentNullException.ThrowIfNull(random);
        if (!Enum.IsDefined(input)) throw new ArgumentOutOfRangeException(nameof(input));
        Input = input; _config = config; Difficulty = Math.Clamp(difficulty, 0, Rules.MaximumDifficulty); Bold = bold; Flash = flash;
        int Roll(int maximum)
        {
            int value = random.NextInt(maximum);
            if (value < 0 || value >= maximum) throw new ArgumentException("Invalid random input.");
            return value;
        }
        _sequence = Enumerable.Range(0, config.SequenceLength).Select(_ => Roll(4)).ToArray();
        _beats = Enumerable.Range(0, config.SequenceLength).Select(index => Rules.RhythmLead
            + index * Rules.RhythmSpacing + (index == 0 ? 0 : (Roll(101) / 50.0 - 1) * Rules.RhythmJitter)).ToArray();
        _targets = Enumerable.Range(0, RequiredHits).Select(index => .25 + Roll(51) / 100.0).ToArray();
        for (int i = 1; i < _targets.Length; i++)
            if (Math.Abs(_targets[i] - _targets[i - 1]) < Window) _targets[i] = _targets[i - 1] < .5 ? .75 : .25;
        _targetCard = Roll(4); ChangedStack = Roll(4);
        _amounts = Enumerable.Range(0, 4).Select(_ => Rules.Denominations[Roll(4)]).ToArray();
        int amountIndex = Array.IndexOf(Rules.Denominations, _amounts[ChangedStack]);
        _changedAmount = Rules.Denominations[(amountIndex + 1 + Roll(3)) % 4];
        _exchanges = Enumerable.Range(0, Rules.TrackSwaps + Difficulty + (bold ? 1 : 0)).Select(_ =>
        {
            int first = Roll(4); return new CardExchange(first, (first + 1 + Roll(3)) % 4);
        }).ToArray();
        bool mirror = Roll(2) == 1;
        TracePoints = Array.AsReadOnly(Enumerable.Range(0, Rules.TraceNodes).Select(i =>
            new SleightPoint(.12 + .76 * i / (Rules.TraceNodes - 1),
                ((i + (mirror ? 1 : 0)) % 2 == 0 ? .28 : .72) + (Roll(11) - 5) / 100.0)).ToArray());
        Cursor = TracePoints[0];
        if (input is MicroInput.Focus or MicroInput.Aim) Cursor = new(.5, .5);
    }

    public int CardAt(int slot)
    {
        int[] cards = { 0, 1, 2, 3 };
        if (!Flash && !FacesVisible)
            for (int i = 0; i < SwapIndex; i++)
            { CardExchange pair = _exchanges[i]; (cards[pair.First], cards[pair.Second]) = (cards[pair.Second], cards[pair.First]); }
        return cards[slot] == _targetCard ? 10 : cards[slot] + 2;
    }
    public int TrackedSlot => Enumerable.Range(0, 4).First(slot => CardAt(slot) == 10);
    public int VisibleAmount(int slot) => !FacesVisible && slot == ChangedStack ? _changedAmount : _amounts[slot];
    public void SetPointer(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentOutOfRangeException(nameof(x));
        if (!Finished) Cursor = new(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
    }
    public void SetDirection(int direction, bool pressed)
    {
        if (direction is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(direction));
        _directions[direction] = pressed;
    }
    public void ReleaseControls() { Holding = false; Array.Clear(_directions); }

    public bool TryGrabTrace(SleightPoint? pointer = null)
    {
        if (Input != MicroInput.Trace || Finished || Holding) return false;
        if (pointer is { } point && !(Distance(ScaleTrace(Cursor), ScaleTrace(point)) <= TraceRadius)) return false;
        if (Step == 0)
        {
            if (Distance(ScaleTrace(Cursor), ScaleTrace(TracePoints[0])) > TraceRadius / 2) return false;
            Step = 1;
        }
        _stable = 0;
        Holding = true;
        return true;
    }

    private SleightPoint ScaleTrace(SleightPoint point) => new(point.X * Rules.TraceAspect, point.Y);


    public void Tick(double delta, bool paused)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (paused) { if (Input == MicroInput.Trace && Step > 0) _traceResume = true; ReleaseControls(); return; }
        if (Finished || MemoryReady) return;
        // Фіксований крок не дозволяє пропустити погляд, перегрів або межу ритму великим кадром.
        while (delta > 1e-9 && !Finished)
        {
            double slice = Math.Min(delta, Math.Min(.005, Duration - Elapsed));
            double dx = (_directions[3] ? 1 : 0) - (_directions[0] ? 1 : 0);
            double dy = (_directions[2] ? 1 : 0) - (_directions[1] ? 1 : 0);
            double length = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            SetPointer(Cursor.X + dx / length * Rules.FocusSpeed * slice / (Input == MicroInput.Trace ? Rules.TraceAspect : 1), Cursor.Y + dy / length * Rules.FocusSpeed * slice);
            Elapsed += slice; delta -= slice;
            switch (Input)
            {
                case MicroInput.Hold:
                    if (Holding && SafeGaze) _held += slice;
                    Exposure = Math.Max(0, Exposure + (Holding && !SafeGaze ? slice : -slice));
                    if (Exposure >= Rules.ExposureLimit) Finish(false, "Клієнт побачив руку: ви не відпустили після попередження.");
                    else if (_held >= _config.HoldSeconds) Finish(true, "Рух завершено під відведеним поглядом.");
                    break;
                case MicroInput.Pressure:
                    Pressure = Math.Clamp(Pressure + (Holding ? Rules.PressureRise : -Rules.PressureFall) * slice, 0, 1);
                    Heat = Math.Clamp(Heat + (Holding ? Rules.HeatRise : -Rules.HeatFall) * slice, 0, 1);
                    bool aligned = Math.Abs(Pressure - Target) <= Window / 2;
                    _stable = aligned ? _stable + slice : 0;
                    if (Heat >= 1) Finish(false, "Механізм перегрівся: клієнти почули педаль.");
                    else if (_stable >= Rules.SettleSeconds) Finish(true, "Тиск втримано в секторі без перегріву.");
                    break;
                case MicroInput.Focus:
                    bool inside = Distance(Cursor, FocusCenter) <= FocusRadius;
                    _held = Math.Max(0, _held + (inside ? slice : -slice));
                    if (_held >= _config.HoldSeconds) Finish(true, "Ви втримали погляд і не видали себе.");
                    break;
                case MicroInput.Trace:
                    if (!Holding && Step > 0 && !_traceResume && !_config.ForgivingTrace)
                    { Finish(false, "Ви відпустили предмет до завершення підміни."); break; }
                    if (Holding)
                    {
                        _traceResume = false;
                        SleightPoint target = TracePoints[Math.Min(Step, TracePoints.Count - 1)];
                        SleightPoint previous = TracePoints[Math.Max(0, Step - 1)];
                        if (SegmentDistance(ScaleTrace(Cursor), ScaleTrace(previous), ScaleTrace(target)) > TraceRadius)
                        {
                            _stable = 0;
                            if (!_config.ForgivingTrace)
                                Finish(false, "Рука вийшла за прикриття: проведіть предмет уздовж лінії.");
                            break;
                        }
                        _stable = Distance(ScaleTrace(Cursor), ScaleTrace(target)) <= TraceRadius / 2 ? _stable + slice : 0;
                        if (_stable >= Rules.TraceDwell)
                        { _stable = 0; if (++Step == TracePoints.Count) Finish(true, "Предмет проведено під прикриттям руки."); }
                    }
                    break;
                case MicroInput.Sequence:
                    if (Elapsed > NextBeat + Window / 2) Finish(false, "Пропущено удар: стежте за наступним рухом на доріжці.");
                    break;
            }
            if (Elapsed >= Duration - 1e-9 && !Finished) Finish(false, "Час вийшов: рух залишився незавершеним.");
        }
    }

    public void Submit(int choice = 0)
    {
        if (Finished || Preview) return;
        switch (Input)
        {
            case MicroInput.Timing:
                double error = Math.Abs(Position - Target) / (Window / 2);
                if (error > 1) Finish(false, "Імпульс пройшов повз сектор. Магніт вимкнено. Поверніться до колеса.");
                else { Sample(1 - error); if (++Step >= RequiredHits) Finish(true, "Усі імпульси спрямовано в потрібні сектори."); }
                break;
            case MicroInput.Memory:
                if (!MemoryReady && choice is >= 0 and < 4)
                {
                    _memoryAnswer.Add(choice);
                    Step++;
                }
                break;
            case MicroInput.Sequence:
                if (choice != _sequence[Step]) { Finish(false, "Обрано інший рух або знак."); break; }
                if (Input == MicroInput.Sequence)
                {
                    if (!RhythmReady) { Finish(false, "Рух поза ритмом: натискайте на лінії удару."); break; }
                    Sample(1 - Math.Abs(Elapsed - NextBeat) / (Window / 2));
                }
                if (++Step == _sequence.Length) Finish(true, "Ритм не збито: колоду заряджено.");
                break;
            case MicroInput.Aim:
                double deviation = Math.Abs((Step == 0 ? Cursor.Y : Cursor.X) - Target) / (Window / 2);
                if (deviation > 1) Finish(false, Step == 0 ? "Неправильний кут: кубик не потрапив у зону бортика." : "Неправильна сила: відскок не погасив обертання.");
                else { if (Step == 0) LockedAngle = Cursor.Y; Sample(1 - deviation); if (++Step == 2) Finish(true, "Кут і силу відскоку підібрано: кубик погасив обертання."); }
                break;
            case MicroInput.Track:
                Finish(choice == TrackedSlot, choice == TrackedSlot ? "Десятку знайдено після перестановок." : "Ви загубили десятку під час перестановки.");
                break;
            case MicroInput.Search:
                if (choice is < 0 or > 3) { Finish(false, "Обрано неіснуючий стек."); break; }
                if (Step == 0)
                {
                    if (choice != ChangedStack) Finish(false, "Цей стек не змінювався: ви зачепили чесного клієнта.");
                    else Step++;
                }
                else Finish(Rules.Denominations[choice] == _amounts[ChangedStack],
                    Rules.Denominations[choice] == _amounts[ChangedStack] ? "Знайдено зміну і доведено початкову суму." : "Стек знайдено, але початкову суму названо неправильно.");
                break;
        }
    }
    public void EraseMemoryDigit()
    {
        if (Input != MicroInput.Memory || Finished || Step == 0)
            return;
        _memoryAnswer.RemoveAt(--Step);
    }

    public void ConfirmMemory()
    {
        if (!MemoryReady || Finished)
            return;

        for (int i = 0; i < _sequence.Length; i++)
        {
            if (_memoryAnswer[i] == _sequence[i])
                continue;
            Finish(false, $"Помилка в цифрі №{i + 1}.");
            return;
        }
        Finish(true, "Шифр відтворено без помилки.");
    }

    public void Cancel() { if (!Finished) Finish(false, "Ви відступили до завершення руху."); }
    private void Sample(double precision) { _precision = (_precision * _samples + precision) / ++_samples; }
    private void Finish(bool success, string reason) { Finished = true; Success = success; Reason = reason; ReleaseControls(); }
    private static double Distance(SleightPoint a, SleightPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static double SegmentDistance(SleightPoint p, SleightPoint a, SleightPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
        double t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Distance(p, new(a.X + t * dx, a.Y + t * dy));
    }
}
