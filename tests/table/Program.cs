using House.Table.Logic;

var timing = new TimingConfig(0.6, 1.0, 2.0, 0.4, 0.62, 0.045, 0.06, 0.12, 0.7, 0.08);
timing.Validate();
QuietWindow window = timing.WindowFor(repetitions: 0, extended: false, gloves: false);
if (!window.Contains(0.51) || window.Contains(0.2))
    throw new InvalidOperationException("Quiet window boundaries failed.");
Console.WriteLine("PASS: ported timing config and quiet window");
