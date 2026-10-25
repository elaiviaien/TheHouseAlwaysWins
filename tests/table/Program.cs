using House.Core;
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
WheelGestureResult wheelResult = magnet.Finish();
if (wheelResult.Dose <= 0 || wheelResult.Charge >= 1 || wheelResult.PeakHeat <= 0 || wheelResult.Exposed)
    throw new InvalidOperationException("Wheel magnet charge, dose and cooling checks failed.");
Console.WriteLine("PASS: wheel magnet impulse, charge and heat checks");

var diceRules = new DiceInputRules(1.25, 0.08, new[] { 0.38, 0.64, 0.50 }, 0.45, 1.4, 0.9);
var diceThrow = new DiceThrowControl(diceRules, rim: 0, assisted: false);
diceThrow.Tick(0.475, held: true, paused: false);
DiceThrowResult throwResult = diceThrow.Release();
if (!throwResult.Thrown || throwResult.Quality < 95 || throwResult.Exposed)
    throw new InvalidOperationException("Dice rim throw near ideal power must yield high quality without exposure.");
Console.WriteLine("PASS: dice throw rim control checks");

var flickConfig = new CoinFlickConfig(
    Title: "Фішки на сукні",
    Width: 720, Height: 400, Radius: 10, MaximumSpeed: 620, Friction: 450, Restitution: 0.9,
    FixedStep: 1.0 / 240.0, StopSpeed: 1.5, MaximumRollingSeconds: 8, CollisionPasses: 3,
    TargetScore: 2, MaximumShots: 40, MinimumPower: 0.05, OpponentThinkSeconds: 0.9,
    OpponentOvershoot: 12, VisitorPrize: 5m, HitScore: 1, BankScore: 2, MaximumRunHits: 3, FoulPenalty: 1,
    Profiles: new[] { new FlickOpponent("patient", "Обережний гість", 35, 0.18, 0.07) },
    Layouts: new[] { new FlickLayout("night_felt", new[] { new FlickPoint(120, 200), new FlickPoint(320, 200), new FlickPoint(520, 200) }, Array.Empty<FlickCup>()) });
flickConfig.Validate();
var flickGame = new CoinFlick(flickConfig, new SeededRandom(7));
if (flickGame.Coins.Count != 3 || !flickGame.Start() || flickGame.State != FlickState.Aiming)
    throw new InvalidOperationException("CoinFlick must initialize configured coins and transition to Aiming on Start.");
Console.WriteLine("PASS: ported coin flick minigame initialization and validation");
