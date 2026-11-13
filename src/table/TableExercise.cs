using Godot;
using House.Core;
using House.Table.Logic;

namespace House.Table;

public sealed record TrickExercise(string Title, string SuccessAction, Func<bool, string> RecordFailure, bool EasyTrace = false)
{
    public string ExitText(bool? result) => result switch
    {
        true => SuccessAction,
        false => "До столу",
        null => "Відмовитися"
    };
}

internal sealed record TableExercise(string Id, string Title, MicroInput? Input = null, int PracticeSeed = 53)
{
    private static readonly TableExercise[] Exercises =
    {
        new("deck", "Перевірка колоди", PracticeSeed: 31),
        new("coins", "Фішки на сукні", PracticeSeed: 41),
        new("micro-Hold", "Ритм руху", MicroInput.Hold),
        new("micro-Memory", "Пам’ять карт", MicroInput.Memory),
        new("micro-Track", "Стеження за картою", MicroInput.Track),
        new("micro-Search", "Змінена ставка", MicroInput.Search),
        new("micro-Trace", "Точний слід", MicroInput.Trace),
        new("micro-Timing", "Імпульс магніту", MicroInput.Timing)
    };

    public static TableExercise? Find(string id) => Array.Find(Exercises, exercise => exercise.Id == id);

    public static TableExercise[] Shuffle(int seed) => Shuffle(new SeededRandom(seed ^ 0x43CAF0));

    public static TableExercise[] Shuffle(IRandom random)
    {
        TableExercise[] order = Exercises.ToArray();
        for (int index = order.Length - 1; index > 0; index--)
        {
            int swap = random.NextInt(index + 1);
            (order[index], order[swap]) = (order[swap], order[index]);
        }
        return order;
    }

    public Control Open(int seed, bool assisted, Action<bool?> close, Action<string> sound,
        string backText = "До каталогу", TrickExercise? trick = null)
    {
        Control game;
        if (Input is MicroInput input)
        {
            string title = trick is null ? Title : $"{Title} · {trick.Title}";
            var overlay = MicroChallengeOverlay.Create(input, title, seed, inShift: trick is not null,
                successAction: trick?.SuccessAction ?? "До столу", recordFailure: trick?.RecordFailure,
                assisted: assisted, easyBounce: input == MicroInput.Trace && trick?.EasyTrace == true, backText: backText);
            overlay.Closed += () => close(overlay.Result);
            overlay.SfxRequested += sound;
            game = overlay;
        }
        else if (Id == "deck")
        {
            var overlay = new DeckCheckOverlay(assisted, seed, backText, trick);
            overlay.Closed += () => close(overlay.Result);
            overlay.SfxRequested += sound;
            game = overlay;
        }
        else
        {
            var overlay = new CoinFlickOverlay(seed, backText, trick);
            overlay.Closed += () => close(overlay.Result);
            overlay.SfxRequested += sound;
            game = overlay;
        }
        game.SetMeta("exercise_id", Id);
        return game;
    }
}
