using House.Core;
using System.Text.Json.Serialization;

namespace House.Table.Logic;

public readonly record struct FlickPoint(double X, double Y)
{
    public static FlickPoint operator +(FlickPoint a, FlickPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static FlickPoint operator -(FlickPoint a, FlickPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static FlickPoint operator *(FlickPoint a, double n) => new(a.X * n, a.Y * n);
    [JsonIgnore] public double Length => Math.Sqrt(X * X + Y * Y);
    [JsonIgnore] public bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Length);
    [JsonIgnore] public FlickPoint Unit => Length > 1e-12 ? this * (1 / Length) : default;
    public double Distance(FlickPoint other) => (this - other).Length;
    public static double Dot(FlickPoint a, FlickPoint b) => a.X * b.X + a.Y * b.Y;
    public override string ToString() => $"({X:0.###}, {Y:0.###})";
}
public sealed record FlickCup(FlickPoint Center, double Radius);
public sealed record FlickLayout(string Id, FlickPoint[] Coins, FlickCup[] Cups, string Title = "");
public sealed record FlickOpponent(string Id, string Title, int ErrorChance, double AngleError, double PowerError);
public sealed record CoinFlickConfig(string Title, double Width, double Height, double Radius, double MaximumSpeed, double Friction,
    double Restitution, double FixedStep, double StopSpeed, double MaximumRollingSeconds, int CollisionPasses, int TargetScore,
    int MaximumShots, double MinimumPower, double OpponentThinkSeconds, double OpponentOvershoot, decimal VisitorPrize,
    int HitScore, int BankScore, int MaximumRunHits, int FoulPenalty,
    FlickOpponent[] Profiles, FlickLayout[] Layouts, int TrickTargetScore = 2, int TrickMaximumShots = 16)
{
    public CoinFlickConfig ForTrick() => this with { TargetScore = TrickTargetScore, MaximumShots = TrickMaximumShots };

    public void Validate()
    {
        double[] positive = { Width, Height, Radius, MaximumSpeed, Friction, Restitution, FixedStep, StopSpeed, MaximumRollingSeconds, MinimumPower, OpponentThinkSeconds, OpponentOvershoot };
        if (string.IsNullOrWhiteSpace(Title) || positive.Any(n => !double.IsFinite(n) || n <= 0) || Restitution > 1 || MinimumPower >= 1
            || MaximumSpeed * FixedStep > Radius / 2 || MaximumSpeed * MinimumPower <= StopSpeed || Width < Radius * 10 || Height < Radius * 10
            || MaximumRollingSeconds <= MaximumSpeed / Friction || CollisionPasses is < 1 or > 8 || TargetScore < 1 || MaximumShots < TargetScore
            || TrickTargetScore < 2 || TrickTargetScore > TargetScore || TrickMaximumShots < TrickTargetScore
            || HitScore < 1 || BankScore <= HitScore || MaximumRunHits < 1 || FoulPenalty < 1
            || VisitorPrize <= 0 || VisitorPrize != decimal.Round(VisitorPrize, 2) || Layouts is null || Layouts.Length == 0 || Profiles is null || Profiles.Length == 0
            || Profiles.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Title) || p.ErrorChance is < 0 or > 100
                || !double.IsFinite(p.AngleError) || !double.IsFinite(p.PowerError) || p.AngleError < 0 || p.AngleError > Math.PI || p.PowerError < 0 || p.PowerError >= 1)
            || Profiles.Select(p => p.Id).Distinct().Count() != Profiles.Length || Layouts.Any(l => l is null) || Layouts.Select(l => l.Id).Distinct().Count() != Layouts.Length)
            throw new ArgumentException("Invalid coin-flick resource.");
        foreach (var layout in Layouts)
        {
            if (layout is null || string.IsNullOrWhiteSpace(layout.Id) || layout.Coins is null || layout.Coins.Length < TargetScore + 1 || layout.Coins.Length > 32 || layout.Cups is null
                || layout.Coins.Any(p => !Inside(p, Radius)) || layout.Cups.Any(c => c is null || !double.IsFinite(c.Radius) || c.Radius <= 0 || !Inside(c.Center, c.Radius)))
                throw new ArgumentException("Invalid coin-flick layout.");
            for (int i = 0; i < layout.Coins.Length; i++)
            {
                if (layout.Coins.Skip(i + 1).Any(p => p.Distance(layout.Coins[i]) <= Radius * 2)
                    || layout.Cups.Any(c => c.Center.Distance(layout.Coins[i]) <= c.Radius + Radius)) throw new ArgumentException("Overlapping coin-flick pieces.");
            }
            for (int i = 0; i < layout.Cups.Length; i++) if (layout.Cups.Skip(i + 1).Any(c => c.Center.Distance(layout.Cups[i].Center) <= c.Radius + layout.Cups[i].Radius))
                    throw new ArgumentException("Overlapping coin-flick cups.");
        }
    }
    private bool Inside(FlickPoint p, double r) => p.Finite && p.X >= r && p.X <= Width - r && p.Y >= r && p.Y <= Height - r;
}
public enum FlickState { Preparing, Aiming, OpponentThinking, Rolling, Won, Lost, Draw, Cancelled }
public sealed record FlickCoin(int Id, FlickPoint Position, FlickPoint Velocity, bool Collected, bool Fallen)
{
    [JsonIgnore] public bool Available => !Collected && !Fallen;
}
public sealed record FlickShot(int Source, double Angle, double Power, bool BankCall = false);
public sealed record FlickContact(int First, int Second);
public sealed record FlickResult(int Shot, int Actor, int Source, IReadOnlyList<FlickContact> Contacts, IReadOnlyList<int> Fallen,
    int? Collected, int CupContacts, int SourceCupContacts, bool BankCall, bool BankBeforeHit, int Awarded, int RunHits,
    int PlayerScore, int OpponentScore, bool Continue, string Reason);
public sealed record FlickSnapshot(FlickState State, int Actor, int Selected, bool Chain, int PlayerScore, int OpponentScore,
    int Shots, int RunHits, double MotionElapsed, double ThinkElapsed, IReadOnlyList<FlickCoin> Coins, FlickShot? OpponentPlan, FlickResult? Last, string Reason);
public sealed record FlickForecast(bool Accepted, FlickResult? Result, IReadOnlyList<FlickCoin> Coins, FlickState State);

public sealed class CoinFlick
{
    private readonly CoinFlickConfig _rules;
    private readonly IRandom _random;
    private readonly FlickCoin[] _coins;
    private readonly FlickCup[] _cups;
    private readonly HashSet<(int First, int Second)> _contacts = new();
    private readonly HashSet<int> _cupContacts = new();
    private readonly HashSet<int> _sourceCups = new();
    private double _accumulator, _motionElapsed, _thinkElapsed;
    private int _source;
    private bool _paused, _bankCall, _bankBeforeHit;
    public FlickState State { get; private set; }
    public int Actor { get; private set; }
    public int Selected { get; private set; }
    public bool Chain { get; private set; }
    public int PlayerScore { get; private set; }
    public int OpponentScore { get; private set; }
    public int Shots { get; private set; }
    public int RunHits { get; private set; }
    public string LayoutId { get; }
    public string LayoutTitle => _rules.Layouts.Single(l => l.Id == LayoutId).Title;
    public FlickOpponent Opponent { get; }
    public FlickShot? OpponentPlan { get; private set; }
    public FlickResult? Last { get; private set; }
    public string Reason { get; private set; } = "Виберіть початок серії. Одне чисте влучання продовжує хід.";
    public IReadOnlyList<FlickCoin> Coins => Array.AsReadOnly((FlickCoin[])_coins.Clone());
    public IReadOnlyList<FlickCup> Cups => Array.AsReadOnly(_cups);
    public bool Paused { get => _paused; set => _paused = value; }
    public bool CanSelect => !Paused && State == FlickState.Aiming && Actor == 0 && !Chain;
    public CoinFlick(CoinFlickConfig config, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(config); ArgumentNullException.ThrowIfNull(random); config.Validate();
        _rules = config with { Layouts = config.Layouts.Select(l => l with { Coins = (FlickPoint[])l.Coins.Clone(), Cups = (FlickCup[])l.Cups.Clone() }).ToArray(), Profiles = (FlickOpponent[])config.Profiles.Clone() };
        _random = random; var layout = _rules.Layouts[random.NextInt(_rules.Layouts.Length)]; LayoutId = layout.Id; Opponent = _rules.Profiles[random.NextInt(_rules.Profiles.Length)];
        _cups = (FlickCup[])layout.Cups.Clone(); _coins = layout.Coins.Select((p, i) => new FlickCoin(i, p, default, false, false)).ToArray();
    }
    private CoinFlick(CoinFlick source)
    {
        _rules = source._rules; _random = new SeededRandom(0); _coins = (FlickCoin[])source._coins.Clone(); _cups = source._cups;
        LayoutId = source.LayoutId; Opponent = source.Opponent; State = FlickState.Aiming; Actor = source.Actor; Selected = source.Selected; Chain = source.Chain;
        PlayerScore = source.PlayerScore; OpponentScore = source.OpponentScore; Shots = source.Shots; RunHits = source.RunHits;
        _fallenBefore.UnionWith(source._fallenBefore);
    }
    public bool Start()
    { if (Paused || State != FlickState.Preparing) return false; State = FlickState.Aiming; Selected = _coins[0].Id; return true; }
    public bool Select(int id)
    { if (!CanSelect || id < 0 || id >= _coins.Length || !_coins[id].Available) return false; Selected = id; return true; }
    public bool Shoot(FlickShot shot)
    { ValidateShot(shot); return !Paused && Actor == 0 && State == FlickState.Aiming && BeginShot(shot); }
    private static void ValidateShot(FlickShot shot)
    {
        ArgumentNullException.ThrowIfNull(shot);
        if (!double.IsFinite(shot.Angle) || !double.IsFinite(shot.Power) || shot.Power is < 0 or > 1) throw new ArgumentException("Invalid flick direction or power.");
    }
    private bool BeginShot(FlickShot shot)
    {
        if (shot.Source < 0 || shot.Source >= _coins.Length || !_coins[shot.Source].Available || shot.Power < _rules.MinimumPower || Chain && shot.Source != Selected) return false;
        Selected = _source = shot.Source; _coins[_source] = _coins[_source] with { Velocity = new FlickPoint(Math.Cos(shot.Angle), Math.Sin(shot.Angle)) * (_rules.MaximumSpeed * shot.Power) };
        State = FlickState.Rolling; OpponentPlan = null; _motionElapsed = 0; _contacts.Clear(); _cupContacts.Clear(); _sourceCups.Clear();
        _bankCall = shot.BankCall; _bankBeforeHit = false; Shots++;
        Reason = "Фішки рухаються. Дочекайтесь повної зупинки."; return true;
    }
    public double FreeTravel(double power)
    { if (!double.IsFinite(power) || power is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(power)); return Math.Pow(_rules.MaximumSpeed * power, 2) / (2 * _rules.Friction); }
    public FlickForecast Forecast(FlickShot shot)
    {
        ValidateShot(shot);
        if (Paused || State is not (FlickState.Aiming or FlickState.OpponentThinking)) return new(false, null, Coins, State);
        var copy = new CoinFlick(this); if (!copy.BeginShot(shot)) return new(false, null, Coins, State);
        while (copy.State == FlickState.Rolling) copy.Tick(_rules.FixedStep);
        return new(true, copy.Last, copy.Coins, copy.State);
    }
    private static double SegmentDistance(FlickPoint p, FlickPoint a, FlickPoint b)
    {
        var d = b - a; double square = FlickPoint.Dot(d, d); double t = square <= 1e-12 ? 0 : Math.Clamp(FlickPoint.Dot(p - a, d) / square, 0, 1);
        return p.Distance(a + d * t);
    }
    private FlickShot PlanOpponent()
    {
        var choices = new List<(int Source, double Angle, double Power, double Cost)>(); var available = _coins.Where(c => c.Available).ToArray();
        foreach (var source in available.Where(c => !Chain || c.Id == Selected)) foreach (var target in available.Where(c => c.Id != source.Id))
            {
                var d = target.Position - source.Position; double distance = d.Length;
                double travel = Math.Max(0, distance - 2 * _rules.Radius) + _rules.OpponentOvershoot;
                double power = Math.Clamp(Math.Sqrt(2 * _rules.Friction * travel) / _rules.MaximumSpeed, _rules.MinimumPower, 1);
                double blocked = _cups.Count(c => SegmentDistance(c.Center, source.Position, target.Position) < c.Radius + _rules.Radius) * _rules.Width;
                blocked += available.Count(c => c.Id != source.Id && c.Id != target.Id && SegmentDistance(c.Position, source.Position, target.Position) < 2 * _rules.Radius) * _rules.Width;
                choices.Add((source.Id, Math.Atan2(d.Y, d.X), power, distance + blocked));
            }
        var sorted = choices.OrderBy(c => c.Cost).ThenBy(c => c.Source).ThenBy(c => c.Angle).Take(3).ToArray();
        var choice = sorted[_random.NextInt(sorted.Length)]; bool error = _random.NextInt(100) < Opponent.ErrorChance;
        double angle = (_random.NextInt(2001) - 1000) / 1000.0, powerError = (_random.NextInt(2001) - 1000) / 1000.0;
        return new(choice.Source, choice.Angle + (error ? angle * Opponent.AngleError : 0), Math.Clamp(choice.Power + (error ? powerError * Opponent.PowerError : 0), _rules.MinimumPower, 1));
    }
    private void PrepareTurn()
    {
        if (!Chain) Selected = _coins.First(c => c.Available).Id;
        _thinkElapsed = 0;
        if (Actor == 1) { OpponentPlan = PlanOpponent(); State = FlickState.OpponentThinking; Reason = "Гість обрав удар. Напрямок і сила вже зафіксовані."; }
        else { OpponentPlan = null; State = FlickState.Aiming; }
    }
    public void Tick(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (Paused || State is not (FlickState.Rolling or FlickState.OpponentThinking)) return;
        _accumulator += delta;
        while (_accumulator + 1e-12 >= _rules.FixedStep && State is FlickState.Rolling or FlickState.OpponentThinking)
        {
            _accumulator -= _rules.FixedStep;
            if (State == FlickState.OpponentThinking)
            { _thinkElapsed += _rules.FixedStep; if (_thinkElapsed + 1e-12 >= _rules.OpponentThinkSeconds) BeginShot(OpponentPlan!); }
            else StepPhysics(_rules.FixedStep);
        }
        if (State is not (FlickState.Rolling or FlickState.OpponentThinking)) _accumulator = 0;
    }
    private void StepPhysics(double step)
    {
        _motionElapsed += step;
        for (int i = 0; i < _coins.Length; i++)
        {
            var c = _coins[i]; if (!c.Available) continue; double speed = c.Velocity.Length;
            double time = Math.Min(step, speed / _rules.Friction), next = Math.Max(0, speed - _rules.Friction * step);
            _coins[i] = c with { Position = c.Position + c.Velocity.Unit * (speed * time - _rules.Friction * time * time / 2), Velocity = next <= _rules.StopSpeed ? default : c.Velocity.Unit * next };
            CheckFallen(i);
        }
        for (int pass = 0; pass < _rules.CollisionPasses; pass++)
        {
            for (int i = 0; i < _coins.Length; i++)
            {
                if (!_coins[i].Available) continue;
                for (int j = i + 1; j < _coins.Length; j++) if (_coins[j].Available) CollideCoins(i, j);
                for (int cup = 0; cup < _cups.Length; cup++) CollideCup(i, cup);
                CheckFallen(i);
            }
        }
        if (_coins.All(c => !c.Available || c.Velocity == default)) Resolve();
        else if (_motionElapsed > _rules.MaximumRollingSeconds)
        { State = FlickState.Draw; Reason = "Рух не завершився безпечно. Партія без виплати — почніть нову."; }
    }
    private void CheckFallen(int i)
    {
        var c = _coins[i]; if (!c.Available) return;
        if (c.Position.X < 0 || c.Position.X > _rules.Width || c.Position.Y < 0 || c.Position.Y > _rules.Height)
            _coins[i] = c with { Fallen = true, Velocity = default };
    }
    private void CollideCoins(int first, int second)
    {
        var a = _coins[first]; var b = _coins[second]; var d = b.Position - a.Position; double distance = d.Length, radius = _rules.Radius * 2;
        if (distance > radius) return;
        var n = distance > 1e-12 ? d.Unit : new FlickPoint(1, 0); double closing = FlickPoint.Dot(b.Velocity - a.Velocity, n);
        if (closing < -1e-9 || distance < radius - 1e-7 && (a.Velocity.Length > 0 || b.Velocity.Length > 0)) _contacts.Add((first, second));
        double overlap = Math.Max(0, radius - distance) / 2;
        var av = a.Velocity; var bv = b.Velocity;
        if (closing < 0) { double impulse = -(1 + _rules.Restitution) * closing / 2; av -= n * impulse; bv += n * impulse; }
        _coins[first] = a with { Position = a.Position - n * overlap, Velocity = av.Length <= _rules.StopSpeed ? default : av };
        _coins[second] = b with { Position = b.Position + n * overlap, Velocity = bv.Length <= _rules.StopSpeed ? default : bv };
        CheckFallen(first); CheckFallen(second);
    }
    private void CollideCup(int coin, int cup)
    {
        var c = _coins[coin]; var obstacle = _cups[cup]; var d = c.Position - obstacle.Center; double distance = d.Length, radius = _rules.Radius + obstacle.Radius;
        if (!c.Available || distance > radius) return; var n = distance > 1e-12 ? d.Unit : new FlickPoint(1, 0);
        double closing = FlickPoint.Dot(c.Velocity, n); var v = closing < 0 ? c.Velocity - n * ((1 + _rules.Restitution) * closing) : c.Velocity;
        if (closing < -1e-9)
        { _cupContacts.Add(cup); if (coin == _source) { _sourceCups.Add(cup); if (_contacts.Count == 0) _bankBeforeHit = true; } }
        _coins[coin] = c with { Position = obstacle.Center + n * radius, Velocity = v.Length <= _rules.StopSpeed ? default : v };
    }
    private void Resolve()
    {
        var fallen = _coins.Where(c => c.Fallen).Select(c => c.Id).ToArray();
        var newlyFallen = fallen.Where(id => !_fallenBefore.Contains(id)).ToArray();
        int? collected = null;
        bool clean = newlyFallen.Length == 0 && _contacts.Count == 1 && _contacts.Any(p => p.First == _source || p.Second == _source);
        bool success = clean && (!_bankCall || _bankBeforeHit); int awarded = 0;
        if (success)
        {
            var contact = _contacts.Single(); collected = contact.First == _source ? contact.Second : contact.First;
            _coins[collected.Value] = _coins[collected.Value] with { Collected = true };
            bool ricochet = _bankBeforeHit;
            awarded = ricochet ? _rules.BankScore : _rules.HitScore;
            if (Actor == 0) PlayerScore += awarded; else OpponentScore += awarded;
            RunHits++;
            int bonus = awarded - _rules.HitScore;
            Reason = ricochet
                ? $"Рикошет від склянки: +{awarded} (бонус +{bonus}). Ціль зібрано."
                : $"Чисте влучання: +{awarded}. Ціль зібрано.";
        }
        else if (newlyFallen.Length > 0)
        { if (Actor == 0) OpponentScore += _rules.FoulPenalty; else PlayerScore += _rules.FoulPenalty; Reason = $"Фішка впала зі столу: +{_rules.FoulPenalty} супернику й передача ходу."; }
        else Reason = clean && _bankCall ? "Рикошет заявлено, але ударна фішка не торкнулась склянки перед ціллю. Очка немає; передача ходу."
            : _contacts.Count == 0 ? "Промах. Хід переходить супернику." : "Зайвий контакт між фішками. Очка немає; передача ходу.";
        _fallenBefore.UnionWith(newlyFallen);
        bool ended = PlayerScore >= _rules.TargetScore || OpponentScore >= _rules.TargetScore || _coins.Count(c => c.Available) < 2 || Shots >= _rules.MaximumShots;
        bool keepTurn = success && RunHits < _rules.MaximumRunHits && !ended;
        if (success && !ended) Reason += keepTurn ? " Продовжіть цією самою фішкою." : " Ліміт серії вичерпано; хід переходить супернику.";
        Last = new(Shots, Actor, _source, Array.AsReadOnly(_contacts.OrderBy(p => p.First).ThenBy(p => p.Second).Select(p => new FlickContact(p.First, p.Second)).ToArray()),
            Array.AsReadOnly(newlyFallen), collected, _cupContacts.Count, _sourceCups.Count, _bankCall, _bankBeforeHit, awarded, RunHits,
            PlayerScore, OpponentScore, keepTurn, Reason);
        Chain = keepTurn;
        if (PlayerScore >= _rules.TargetScore) { State = FlickState.Won; Reason = $"Ви (круп'є) перемогли {PlayerScore}:{OpponentScore} — першим набрали {_rules.TargetScore} оч."; }
        else if (OpponentScore >= _rules.TargetScore) { State = FlickState.Lost; Reason = $"Гість переміг {OpponentScore}:{PlayerScore} — першим набрав {_rules.TargetScore} оч."; }
        else if (_coins.Count(c => c.Available) < 2 || Shots >= _rules.MaximumShots)
        {
            State = PlayerScore == OpponentScore ? FlickState.Draw : PlayerScore > OpponentScore ? FlickState.Won : FlickState.Lost;
            Reason = State switch
            {
                FlickState.Won => $"Фішки або удари вичерпано. Ви (круп'є) перемогли за рахунком {PlayerScore}:{OpponentScore}.",
                FlickState.Lost => $"Фішки або удари вичерпано. Гість переміг за рахунком {OpponentScore}:{PlayerScore}.",
                _ => $"Фішки або удари вичерпано. Нічия {PlayerScore}:{OpponentScore} — перемоги немає."
            };
        }
        else { if (!keepTurn) { Actor = 1 - Actor; RunHits = 0; } PrepareTurn(); }
    }
    private readonly HashSet<int> _fallenBefore = new();
    public void Cancel() { if (State is FlickState.Preparing or FlickState.Aiming or FlickState.OpponentThinking or FlickState.Rolling) { State = FlickState.Cancelled; Reason = "Партію закрито без результату."; } }
    public FlickSnapshot Snapshot() => new(State, Actor, Selected, Chain, PlayerScore, OpponentScore, Shots, RunHits, _motionElapsed, _thinkElapsed, Coins, OpponentPlan, Last, Reason);
}
