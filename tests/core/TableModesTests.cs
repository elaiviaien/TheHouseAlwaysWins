using House.Core;
using House.Core.Modes;

namespace House.Core.Checks;

public class TableModesTests
{
    [Fact]
    public void PlaylistCoversAllThreeTables()
    {
        CasinoGameType[] games = ShiftGamePlaylist.Generate(6, new SeededRandom(19));
        Assert.Equal(6, games.Length);
        Assert.Contains(CasinoGameType.Blackjack, games);
        Assert.Contains(CasinoGameType.Roulette, games);
        Assert.Contains(CasinoGameType.Dice, games);
        Assert.Equal("Рулетка", ShiftGamePlaylist.DisplayName(CasinoGameType.Roulette));
    }

    [Fact]
    public void RoulettePayoutsAndSteering()
    {
        var game = new RouletteGame(new SeededRandom(5), 100);
        game.AddBet(RouletteBetType.Red, 10);
        game.AddBet(RouletteBetType.Number, 5, 17);
        game.SteerNextSpin(17);
        RouletteResult result = game.Spin();
        Assert.Equal(17, result.Number);
        Assert.Equal(15, result.Staked);
        Assert.Equal(180, result.Returned);
        Assert.Equal(165, result.Profit);
    }

    [Fact]
    public void DiceRollAndBank()
    {
        var dice = new DiceGame(new SeededRandom(9), 5);
        dice.LoadNextRoll(4, 4);
        DiceResult roll = dice.Roll();
        Assert.True(!roll.Bust);
        Assert.Equal(40, roll.Pending);
        dice.Bank();
        Assert.Equal(40, dice.Secured);
        Assert.True(dice.Ended);
    }
}
