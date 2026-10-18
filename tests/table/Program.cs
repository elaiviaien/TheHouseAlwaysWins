using House.Table.Logic;

var timing = new TimingConfig(0.6, 1.0, 2.0, 0.4, 0.62, 0.045, 0.06, 0.12, 0.7, 0.08);
timing.Validate();
QuietWindow baseWindow = timing.WindowFor(repetitions: 0, extended: false, gloves: false);
QuietWindow repeated = timing.WindowFor(repetitions: 3, extended: false, gloves: false);
QuietWindow assisted = timing.WindowFor(repetitions: 0, extended: true, gloves: false);
if (!baseWindow.Contains(0.51) || baseWindow.Contains(0.2)
    || (repeated.End - repeated.Start) >= (baseWindow.End - baseWindow.Start)
    || (assisted.End - assisted.Start) <= (baseWindow.End - baseWindow.Start))
    throw new InvalidOperationException("Timing quiet window narrowing and assist bounds failed.");
Console.WriteLine("PASS: ported timing config and quiet window");

var wheelRules = new WheelInputRules(
    PeriodSeconds: 3.2,
    DurationSeconds: 10,
    ContactWidth: 0.025,
    MagnetDrain: 0.28,
    PedalDrain: 0.16,
    MagnetHeat: 0.65,
    PedalHeat: 0.38,
    Cooling: 0.42,
    PedalSpeed: 0.38,
    DoseThresholds: new[] { 0.12, 0.30, 0.52 },
    ExposureHeat: 0.8,
    AssistedContactMultiplier: 1.6);

var magnet = new WheelManipulation(wheelRules, WheelTool.Magnet, targetIndex: 0, radius: 2, assisted: true);
magnet.Tick(0.25, held: true, paused: false);
magnet.Tick(0.25, held: false, paused: false);
WheelGestureResult result = magnet.Finish();
if (result.Dose <= 0 || result.Charge >= 1 || result.PeakHeat <= 0 || result.Exposed)
    throw new InvalidOperationException("Wheel magnet charge, dose and cooling checks failed.");
Console.WriteLine("PASS: wheel magnet impulse, charge and heat checks");
