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
public sealed record FlickShot(int Source, double Angle, double Power);
public sealed record FlickResult(int Shot, int Awarded, bool BankBeforeHit, bool CoinFell);

public sealed class CoinFlick
{
    private readonly CoinFlickConfig _rules;
    private readonly IRandom _random;
    private readonly FlickCoin[] _coins;
    private readonly FlickCup[] _cups;
    private readonly HashSet<(int First, int Second)> _contacts = new();
    private double _accumulator;
    private double _motionElapsed;
    private double _thinkElapsed;
    private int _source;
    private bool _coinFell;
    private bool _bankBeforeHit;
    private FlickShot? _opponentShot;

    public FlickState State { get; private set; }
    public int Actor { get; private set; }
    public int Selected { get; private set; }
    public bool Chain { get; private set; }
    public int PlayerScore { get; private set; }
    public int OpponentScore { get; private set; }
    public int Shots { get; private set; }
    public int RunHits { get; private set; }
    public string LayoutId { get; }
    public FlickOpponent Opponent { get; }
    public FlickResult? Last { get; private set; }
    public string Reason { get; private set; } = "Виберіть початок серії. Одне чисте влучання продовжує хід.";
    public IReadOnlyList<FlickCoin> Coins => Array.AsReadOnly((FlickCoin[])_coins.Clone());
    public IReadOnlyList<FlickCup> Cups => Array.AsReadOnly(_cups);
    public bool Paused { get; set; }
    public bool CanSelect => !Paused && State == FlickState.Aiming && Actor == 0 && !Chain;

    public CoinFlick(CoinFlickConfig config, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(random);
        config.Validate();

        _rules = config;
        _random = random;
        FlickLayout layout = config.Layouts[random.NextInt(config.Layouts.Length)];
        LayoutId = layout.Id;
        Opponent = config.Profiles[random.NextInt(config.Profiles.Length)];
        _cups = (FlickCup[])layout.Cups.Clone();
        _coins = layout.Coins.Select((position, id) => new FlickCoin(id, position, default, false, false)).ToArray();
    }

    public bool Start()
    {
        if (Paused || State != FlickState.Preparing)
            return false;

        Selected = _coins[0].Id;
        State = FlickState.Aiming;
        return true;
    }

    public bool Select(int id)
    {
        if (!CanSelect || id < 0 || id >= _coins.Length || !_coins[id].Available)
            return false;

        Selected = id;
        return true;
    }

    public bool Shoot(FlickShot shot)
    {
        ArgumentNullException.ThrowIfNull(shot);
        if (!double.IsFinite(shot.Angle) || !double.IsFinite(shot.Power) || shot.Power is < 0 or > 1)
            throw new ArgumentException("Invalid flick direction or power.", nameof(shot));

        return !Paused && Actor == 0 && State == FlickState.Aiming && BeginShot(shot);
    }

    private bool BeginShot(FlickShot shot)
    {
        if (shot.Source < 0 || shot.Source >= _coins.Length || !_coins[shot.Source].Available
            || shot.Power < _rules.MinimumPower || (Chain && shot.Source != Selected))
            return false;

        Selected = _source = shot.Source;
        var direction = new FlickPoint(Math.Cos(shot.Angle), Math.Sin(shot.Angle));
        _coins[_source] = _coins[_source] with { Velocity = direction * (_rules.MaximumSpeed * shot.Power) };

        _opponentShot = null;
        _motionElapsed = 0;
        _contacts.Clear();
        _coinFell = false;
        _bankBeforeHit = false;
        Shots++;
        State = FlickState.Rolling;
        Reason = "Фішки рухаються. Дочекайтесь повної зупинки.";
        return true;
    }

    private static double SegmentDistance(FlickPoint point, FlickPoint start, FlickPoint end)
    {
        FlickPoint offset = end - start;
        double lengthSquared = FlickPoint.Dot(offset, offset);
        double along = lengthSquared <= 1e-12
            ? 0
            : Math.Clamp(FlickPoint.Dot(point - start, offset) / lengthSquared, 0, 1);
        return point.Distance(start + offset * along);
    }

    private FlickShot ChooseOpponentShot()
    {
        var candidates = new List<(FlickShot Shot, double Cost)>();
        FlickCoin[] available = _coins.Where(coin => coin.Available).ToArray();
        foreach (FlickCoin source in available)
        {
            if (Chain && source.Id != Selected)
                continue;

            foreach (FlickCoin target in available)
            {
                if (target.Id == source.Id)
                    continue;

                FlickPoint direction = target.Position - source.Position;
                double distance = direction.Length;
                double travel = Math.Max(0, distance - 2 * _rules.Radius) + _rules.OpponentOvershoot;
                double power = Math.Clamp(Math.Sqrt(2 * _rules.Friction * travel) / _rules.MaximumSpeed,
                    _rules.MinimumPower, 1);

                // Гість віддає перевагу короткому удару, якщо по дорозі немає склянок чи інших фішок.
                double obstacleCost = _cups.Count(cup =>
                    SegmentDistance(cup.Center, source.Position, target.Position) < cup.Radius + _rules.Radius) * _rules.Width;
                obstacleCost += available.Count(coin => coin.Id != source.Id && coin.Id != target.Id
                    && SegmentDistance(coin.Position, source.Position, target.Position) < 2 * _rules.Radius) * _rules.Width;

                var shot = new FlickShot(source.Id, Math.Atan2(direction.Y, direction.X), power);
                candidates.Add((shot, distance + obstacleCost));
            }
        }

        FlickShot[] shortlist = candidates.OrderBy(candidate => candidate.Cost)
            .ThenBy(candidate => candidate.Shot.Source)
            .ThenBy(candidate => candidate.Shot.Angle)
            .Take(3).Select(candidate => candidate.Shot).ToArray();
        FlickShot choice = shortlist[_random.NextInt(shortlist.Length)];
        bool miss = _random.NextInt(100) < Opponent.ErrorChance;
        double angleError = (_random.NextInt(2001) - 1000) / 1000.0;
        double powerError = (_random.NextInt(2001) - 1000) / 1000.0;
        if (!miss)
            return choice;

        return choice with
        {
            Angle = choice.Angle + angleError * Opponent.AngleError,
            Power = Math.Clamp(choice.Power + powerError * Opponent.PowerError, _rules.MinimumPower, 1)
        };
    }

    private void PrepareTurn()
    {
        if (!Chain)
            Selected = _coins.First(coin => coin.Available).Id;

        if (Actor == 0)
        {
            State = FlickState.Aiming;
            return;
        }

        _thinkElapsed = 0;
        _opponentShot = ChooseOpponentShot();
        State = FlickState.OpponentThinking;
        Reason = "Гість обрав удар. Напрямок і сила вже зафіксовані.";
    }

    public void Tick(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        if (Paused || State is not (FlickState.Rolling or FlickState.OpponentThinking))
            return;

        // Малий крок не дає швидкій фішці перескочити через край склянки за один кадр.
        _accumulator += delta;
        while (_accumulator + 1e-12 >= _rules.FixedStep
            && State is (FlickState.Rolling or FlickState.OpponentThinking))
        {
            _accumulator -= _rules.FixedStep;
            if (_opponentShot is FlickShot shot)
            {
                _thinkElapsed += _rules.FixedStep;
                if (_thinkElapsed + 1e-12 >= _rules.OpponentThinkSeconds)
                    BeginShot(shot);
            }
            else
            {
                StepPhysics(_rules.FixedStep);
            }
        }

        if (State is not (FlickState.Rolling or FlickState.OpponentThinking))
            _accumulator = 0;
    }

    private void StepPhysics(double step)
    {
        _motionElapsed += step;
        for (int index = 0; index < _coins.Length; index++)
        {
            FlickCoin coin = _coins[index];
            if (!coin.Available)
                continue;

            double speed = coin.Velocity.Length;
            double movingTime = Math.Min(step, speed / _rules.Friction);
            double nextSpeed = Math.Max(0, speed - _rules.Friction * step);
            double travel = speed * movingTime - _rules.Friction * movingTime * movingTime / 2;
            FlickPoint direction = coin.Velocity.Unit;
            _coins[index] = coin with
            {
                Position = coin.Position + direction * travel,
                Velocity = nextSpeed <= _rules.StopSpeed ? default : direction * nextSpeed
            };
            CheckFallen(index);
        }

        // Одне зіткнення може посунути фішку на сусідню, тому перевіряємо їх кілька разів.
        for (int pass = 0; pass < _rules.CollisionPasses; pass++)
        {
            for (int index = 0; index < _coins.Length; index++)
            {
                if (!_coins[index].Available)
                    continue;

                for (int other = index + 1; other < _coins.Length; other++)
                {
                    if (_coins[other].Available)
                        CollideCoins(index, other);
                }
                for (int cup = 0; cup < _cups.Length; cup++)
                    CollideCup(index, cup);

                CheckFallen(index);
            }
        }

        if (_coins.All(coin => !coin.Available || coin.Velocity == default))
        {
            ScoreShot();
        }
        else if (_motionElapsed > _rules.MaximumRollingSeconds)
        {
            State = FlickState.Draw;
            Reason = "Рух не завершився безпечно. Партія без виплати — почніть нову.";
        }
    }

    private void CheckFallen(int index)
    {
        FlickCoin coin = _coins[index];
        if (!coin.Available)
            return;

        FlickPoint position = coin.Position;
        if (position.X < 0 || position.X > _rules.Width || position.Y < 0 || position.Y > _rules.Height)
        {
            _coins[index] = coin with { Fallen = true, Velocity = default };
            _coinFell = true;
        }
    }

    private void CollideCoins(int first, int second)
    {
        FlickCoin a = _coins[first];
        FlickCoin b = _coins[second];
        FlickPoint offset = b.Position - a.Position;
        double distance = offset.Length;
        double diameter = _rules.Radius * 2;
        if (distance > diameter)
            return;

        FlickPoint normal = distance > 1e-12 ? offset.Unit : new FlickPoint(1, 0);
        double closing = FlickPoint.Dot(b.Velocity - a.Velocity, normal);
        if (closing < -1e-9 || (distance < diameter - 1e-7 && (a.Velocity.Length > 0 || b.Velocity.Length > 0)))
            _contacts.Add((first, second));

        double overlap = Math.Max(0, diameter - distance) / 2;
        FlickPoint firstVelocity = a.Velocity;
        FlickPoint secondVelocity = b.Velocity;
        if (closing < 0)
        {
            double impulse = -(1 + _rules.Restitution) * closing / 2;
            firstVelocity -= normal * impulse;
            secondVelocity += normal * impulse;
        }

        _coins[first] = a with
        {
            Position = a.Position - normal * overlap,
            Velocity = firstVelocity.Length <= _rules.StopSpeed ? default : firstVelocity
        };
        _coins[second] = b with
        {
            Position = b.Position + normal * overlap,
            Velocity = secondVelocity.Length <= _rules.StopSpeed ? default : secondVelocity
        };
        CheckFallen(first);
        CheckFallen(second);
    }

    private void CollideCup(int coinIndex, int cupIndex)
    {
        FlickCoin coin = _coins[coinIndex];
        FlickCup cup = _cups[cupIndex];
        FlickPoint offset = coin.Position - cup.Center;
        double distance = offset.Length;
        double contactDistance = _rules.Radius + cup.Radius;
        if (!coin.Available || distance > contactDistance)
            return;

        FlickPoint normal = distance > 1e-12 ? offset.Unit : new FlickPoint(1, 0);
        double closing = FlickPoint.Dot(coin.Velocity, normal);
        FlickPoint velocity = closing < 0
            ? coin.Velocity - normal * ((1 + _rules.Restitution) * closing)
            : coin.Velocity;
        if (closing < -1e-9 && coinIndex == _source && _contacts.Count == 0)
            _bankBeforeHit = true;

        _coins[coinIndex] = coin with
        {
            Position = cup.Center + normal * contactDistance,
            Velocity = velocity.Length <= _rules.StopSpeed ? default : velocity
        };
    }

    private void ScoreShot()
    {
        int awarded = 0;
        if (_coinFell)
        {
            if (Actor == 0)
                OpponentScore += _rules.FoulPenalty;
            else
                PlayerScore += _rules.FoulPenalty;
            Reason = $"Фішка впала зі столу: +{_rules.FoulPenalty} супернику й передача ходу.";
        }
        else if (_contacts.Count == 1 && _contacts.Any(contact => contact.First == _source || contact.Second == _source))
        {
            var contact = _contacts.Single();
            int target = contact.First == _source ? contact.Second : contact.First;
            _coins[target] = _coins[target] with { Collected = true };

            awarded = _bankBeforeHit ? _rules.BankScore : _rules.HitScore;
            if (Actor == 0)
                PlayerScore += awarded;
            else
                OpponentScore += awarded;
            RunHits++;
            Reason = _bankBeforeHit
                ? $"Рикошет від склянки: +{awarded} (бонус +{awarded - _rules.HitScore}). Ціль зібрано."
                : $"Чисте влучання: +{awarded}. Ціль зібрано.";
        }
        else
        {
            Reason = _contacts.Count == 0
                ? "Промах. Хід переходить супернику."
                : "Зайвий контакт між фішками. Очка немає; передача ходу.";
        }

        Last = new FlickResult(Shots, awarded, _bankBeforeHit, _coinFell);
        if (EndMatch())
        {
            Chain = false;
            return;
        }

        Chain = awarded > 0 && RunHits < _rules.MaximumRunHits;
        if (awarded > 0)
        {
            Reason += Chain
                ? " Продовжіть цією самою фішкою."
                : " Ліміт серії вичерпано; хід переходить супернику.";
        }

        if (!Chain)
        {
            Actor = 1 - Actor;
            RunHits = 0;
        }
        PrepareTurn();
    }

    private bool EndMatch()
    {
        if (PlayerScore >= _rules.TargetScore)
        {
            State = FlickState.Won;
            Reason = $"Ви (круп'є) перемогли {PlayerScore}:{OpponentScore} — першим набрали {_rules.TargetScore} оч.";
        }
        else if (OpponentScore >= _rules.TargetScore)
        {
            State = FlickState.Lost;
            Reason = $"Гість переміг {OpponentScore}:{PlayerScore} — першим набрав {_rules.TargetScore} оч.";
        }
        else if (_coins.Count(coin => coin.Available) < 2 || Shots >= _rules.MaximumShots)
        {
            State = PlayerScore.CompareTo(OpponentScore) switch
            {
                > 0 => FlickState.Won,
                < 0 => FlickState.Lost,
                _ => FlickState.Draw
            };
            Reason = State switch
            {
                FlickState.Won => $"Фішки або удари вичерпано. Ви (круп'є) перемогли за рахунком {PlayerScore}:{OpponentScore}.",
                FlickState.Lost => $"Фішки або удари вичерпано. Гість переміг за рахунком {OpponentScore}:{PlayerScore}.",
                _ => $"Фішки або удари вичерпано. Нічия {PlayerScore}:{OpponentScore} — перемоги немає."
            };
        }
        else
        {
            return false;
        }
        return true;
    }

    public void Cancel()
    {
        if (State is FlickState.Preparing or FlickState.Aiming or FlickState.OpponentThinking or FlickState.Rolling)
        {
            State = FlickState.Cancelled;
            Reason = "Партію закрито без результату.";
        }
    }
}
