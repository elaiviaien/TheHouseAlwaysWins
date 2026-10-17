using House.Core;
using House.Core.Modes;

namespace House.Core.Checks;

internal static class TableModesChecks
{
    public static void PlaylistCoversAllThreeTables()
    {
        CasinoGameType[] games = ShiftGamePlaylist.Generate(6, new SeededRandom(19));
        Check.Equal(6, games.Length);
        Check.True(games.Contains(CasinoGameType.Blackjack));
        Check.True(games.Contains(CasinoGameType.Roulette));
        Check.True(games.Contains(CasinoGameType.Dice));
        Check.Equal("Рулетка", ShiftGamePlaylist.DisplayName(CasinoGameType.Roulette));
    }

    public static void RoulettePayoutsAndSteering()
    {
        var game = new RouletteGame(new SeededRandom(5), 100);
        game.AddBet(RouletteBetType.Red, 10);
        game.AddBet(RouletteBetType.Number, 5, 17);
        game.SteerNextSpin(17);
        RouletteResult result = game.Spin();
        Check.Equal(17, result.Number);
        Check.Equal(15, result.Staked);
        Check.Equal(180, result.Returned);
        Check.Equal(165, result.Profit);
    }

    public static void DiceRollAndBank()
    {
        var dice = new DiceGame(new SeededRandom(9), 5);
        dice.LoadNextRoll(4, 4);
        DiceResult roll = dice.Roll();
        Check.True(!roll.Bust);
        Check.Equal(40, roll.Pending);
        dice.Bank();
        Check.Equal(40, dice.Secured);
        Check.True(dice.Ended);
    }
}
