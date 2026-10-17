namespace House.Core;

public static class ShiftGamePlaylist
{
    public static CasinoGameType[] Generate(int rounds, IRandom random)
    {
        if (rounds <= 0) throw new ArgumentOutOfRangeException(nameof(rounds));
        ArgumentNullException.ThrowIfNull(random);

        var games = new CasinoGameType[rounds];
        for (int index = 0; index < rounds; index++)
        {
            int choice = random.NextInt(3);
            if (choice is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(random));
            games[index] = (CasinoGameType)choice;
        }

        // Гарантуємо, що при достатній кількості раундів за зміну гравець побуває за різними іграми.
        if (rounds >= 3)
        {
            foreach (CasinoGameType required in Enum.GetValues<CasinoGameType>())
            {
                if (games.Contains(required)) continue;
                int replaceIndex = Array.FindIndex(games, game => games.Count(value => value == game) > 1);
                games[replaceIndex] = required;
            }
        }

        return games;
    }

    public static string DisplayName(CasinoGameType game) => game switch
    {
        CasinoGameType.Blackjack => "Блекджек",
        CasinoGameType.Roulette => "Рулетка",
        CasinoGameType.Dice => "Кості",
        _ => throw new ArgumentOutOfRangeException(nameof(game))
    };
}
