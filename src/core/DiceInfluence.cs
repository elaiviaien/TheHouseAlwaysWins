namespace House.Core;

public enum DieTurn { North, South, East, West, Clockwise, Counterclockwise }

public sealed record DieOrientation
{
    private DieOrientation(int top, int front, int right)
    {
        Top = top;
        Front = front;
        Right = right;
    }

    public int Top { get; }
    public int Front { get; }
    public int Right { get; }
    public int Bottom => 7 - Top;
    public int Back => 7 - Front;
    public int Left => 7 - Right;

    public static DieOrientation Standard => new(1, 2, 3);

    public DieOrientation Turn(DieTurn turn) => turn switch
    {
        DieTurn.North => new(Back, Top, Right),
        DieTurn.South => new(Front, Bottom, Right),
        DieTurn.East => new(Left, Front, Top),
        DieTurn.West => new(Right, Front, Bottom),
        DieTurn.Clockwise => new(Top, Right, Back),
        DieTurn.Counterclockwise => new(Top, Left, Front),
        _ => throw new ArgumentOutOfRangeException(nameof(turn))
    };
}

public sealed record DiceInfluenceRules(int MinimumControlPercent, int MaximumControlPercent)
{
    public void Validate()
    {
        if (MinimumControlPercent is < 0 or > 99
            || MaximumControlPercent < MinimumControlPercent
            || MaximumControlPercent > 99)
            throw new InvalidDataException("Invalid one-face bounce influence rules.");
    }
}

public sealed record DiceBouncePreview(
    bool Legal,
    string Reason,
    int TargetFace,
    decimal TargetFaceProbability,
    IReadOnlyList<int> FaceWeights);

public sealed class DiceBouncePlanner
{
    private readonly DiceInfluenceRules _rules;

    public DiceBouncePlanner(DiceInfluenceRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        _rules = rules;
    }

    public DiceBouncePreview Preview(DieOrientation orientation, int quality)
    {
        ArgumentNullException.ThrowIfNull(orientation);
        if (quality is < 0 or > 100)
            return new(false, "Неприпустима якість підготовки відскоку.", 0, 0m, Array.Empty<int>());

        int control = _rules.MinimumControlPercent
            + (_rules.MaximumControlPercent - _rules.MinimumControlPercent) * quality / 100;
        int target = orientation.Top;
        int[] weights = Enumerable.Range(1, 6)
            .Select(face => 100 - control + (face == target ? 6 * control : 0))
            .ToArray();
        int total = weights.Sum();
        return new(
            true,
            "Підготовка відскоку підсилює одну грань першого кубика; другий кубик лишається випадковим.",
            target,
            (decimal)weights[target - 1] / total,
            Array.AsReadOnly(weights));
    }

    public (int First, int Second) RollPrepared(DiceBouncePreview preview, IRandom random)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(random);
        if (!preview.Legal || preview.FaceWeights.Count != 6)
            throw new InvalidOperationException("Cannot roll from an invalid dice bounce preview.");

        int total = preview.FaceWeights.Sum();
        int pick = random.NextInt(total);
        int cumulative = 0;
        int first = 6;
        for (int face = 1; face <= 6; face++)
        {
            cumulative += preview.FaceWeights[face - 1];
            if (pick < cumulative)
            {
                first = face;
                break;
            }
        }
        int second = random.NextInt(6) + 1;
        return (first, second);
    }
}
