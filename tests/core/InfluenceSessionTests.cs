using House.Core;
using House.Core.Modes;

namespace House.Core.Checks;

public class InfluenceSessionTests
{
    [Fact]
    public void RouletteWeightsAndDiceBounce()
    {
        var wheelRules = new RouletteInfluenceRules(100, new[] { 50, 125, 250 }, 2);
        var wheelPlanner = new RouletteInfluencePlanner(wheelRules);
        int[] targets = RouletteInfluencePlanner.TargetPockets(0, 1);
        Assert.Equal(3, targets.Length);
        Assert.True(targets.Contains(0) && targets.Contains(32) && targets.Contains(26));

        var bets = new[] { new RouletteBet(RouletteBetType.Red, 0, 10) };
        RouletteInfluencePreview preview = wheelPlanner.Preview(bets, center: 0, radius: 1, strength: 3);
        Assert.True(preview.Legal);
        Assert.Equal(37, preview.Pockets.Count);
        Assert.True(preview.TargetProbability > 3m / 37m);

        var rngA = new SeededRandom(42);
        var rngB = new SeededRandom(42);
        int pocketA = wheelPlanner.PickWeightedPocket(preview, rngA);
        int pocketB = wheelPlanner.PickWeightedPocket(preview, rngB);
        Assert.Equal(pocketA, pocketB);
        Assert.True(pocketA is >= 0 and <= 36);

        RouletteInfluencePreview invalid = wheelPlanner.Preview(bets, center: 0, radius: 5, strength: 1);
        Assert.True(!invalid.Legal);

        var die = DieOrientation.Standard.Turn(DieTurn.North).Turn(DieTurn.East);
        Assert.True(die.Top is >= 1 and <= 6 && die.Top + die.Bottom == 7 && die.Front + die.Back == 7 && die.Left + die.Right == 7);

        var dicePlanner = new DiceBouncePlanner(new DiceInfluenceRules(10, 55));
        DiceBouncePreview lowQ = dicePlanner.Preview(die, quality: 0);
        DiceBouncePreview highQ = dicePlanner.Preview(die, quality: 100);
        Assert.True(lowQ.Legal && highQ.Legal);
        Assert.True(highQ.TargetFaceProbability > lowQ.TargetFaceProbability);
        Assert.True(highQ.TargetFaceProbability < 1m);

        (int f1, int s1) = dicePlanner.RollPrepared(highQ, new SeededRandom(99));
        (int f2, int s2) = dicePlanner.RollPrepared(highQ, new SeededRandom(99));
        Assert.Equal(f1, f2);
        Assert.Equal(s1, s2);
        Assert.True(f1 is >= 1 and <= 6 && s1 is >= 1 and <= 6);
    }
}
