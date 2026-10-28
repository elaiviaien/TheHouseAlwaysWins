using House.Core;
using House.Core.Modes;

namespace House.Core.Checks;

internal static class InfluenceSessionChecks
{
    public static void RouletteWeightsAndDiceBounce()
    {
        var wheelRules = new RouletteInfluenceRules(100, new[] { 50, 125, 250 }, 2);
        var wheelPlanner = new RouletteInfluencePlanner(wheelRules);
        int[] targets = RouletteInfluencePlanner.TargetPockets(0, 1);
        Check.Equal(3, targets.Length);
        Check.True(targets.Contains(0) && targets.Contains(32) && targets.Contains(26));

        var bets = new[] { new RouletteBet(RouletteBetType.Red, 0, 10) };
        RouletteInfluencePreview preview = wheelPlanner.Preview(bets, center: 0, radius: 1, strength: 3);
        Check.True(preview.Legal);
        Check.Equal(37, preview.Pockets.Count);
        Check.True(preview.TargetProbability > 3m / 37m);

        var rngA = new SeededRandom(42);
        var rngB = new SeededRandom(42);
        int pocketA = wheelPlanner.PickWeightedPocket(preview, rngA);
        int pocketB = wheelPlanner.PickWeightedPocket(preview, rngB);
        Check.Equal(pocketA, pocketB);
        Check.True(pocketA is >= 0 and <= 36);

        RouletteInfluencePreview invalid = wheelPlanner.Preview(bets, center: 0, radius: 5, strength: 1);
        Check.True(!invalid.Legal);

        var die = DieOrientation.Standard.Turn(DieTurn.North).Turn(DieTurn.East);
        Check.True(die.Top is >= 1 and <= 6 && die.Top + die.Bottom == 7 && die.Front + die.Back == 7 && die.Left + die.Right == 7);

        var dicePlanner = new DiceBouncePlanner(new DiceInfluenceRules(10, 55));
        DiceBouncePreview lowQ = dicePlanner.Preview(die, quality: 0);
        DiceBouncePreview highQ = dicePlanner.Preview(die, quality: 100);
        Check.True(lowQ.Legal && highQ.Legal);
        Check.True(highQ.TargetFaceProbability > lowQ.TargetFaceProbability);
        Check.True(highQ.TargetFaceProbability < 1m);

        (int f1, int s1) = dicePlanner.RollPrepared(highQ, new SeededRandom(99));
        (int f2, int s2) = dicePlanner.RollPrepared(highQ, new SeededRandom(99));
        Check.Equal(f1, f2);
        Check.Equal(s1, s2);
        Check.True(f1 is >= 1 and <= 6 && s1 is >= 1 and <= 6);
    }
}
