namespace House.Screens.Logic;

public sealed record TutorialHint(string Title, string Body, string Image);

public sealed record TutorialConfig(TutorialHint[] Hints)
{
    public void Validate()
    {
        if (Hints is null || Hints.Length == 0
            || Hints.Any(h => h is null || string.IsNullOrWhiteSpace(h.Title)
                || string.IsNullOrWhiteSpace(h.Body) || string.IsNullOrWhiteSpace(h.Image)))
            throw new ArgumentException("Tutorial configuration requires at least one valid hint.");
    }
}

public sealed record GuideCard(string Title, string Body, string Image, string? Action = null);

public sealed record GuideLesson(string Title, string Lead, GuideCard[] Cards, string Takeaway);

public sealed record FirstGameGuideConfig(GuideLesson[] Lessons)
{
    public void Validate()
    {
        if (Lessons is null || Lessons.Length == 0)
            throw new ArgumentException("Guide requires at least one lesson.");

        foreach (GuideLesson lesson in Lessons)
        {
            if (lesson is null || string.IsNullOrWhiteSpace(lesson.Title)
                || string.IsNullOrWhiteSpace(lesson.Lead)
                || string.IsNullOrWhiteSpace(lesson.Takeaway)
                || lesson.Cards is null || lesson.Cards.Length == 0)
                throw new ArgumentException("Invalid guide lesson.");

            foreach (GuideCard card in lesson.Cards)
            {
                if (card is null || string.IsNullOrWhiteSpace(card.Title)
                    || string.IsNullOrWhiteSpace(card.Body)
                    || !IsSafeAssetPath(card.Image))
                    throw new ArgumentException("Invalid guide card.");
            }
        }
    }

    internal static bool IsSafeAssetPath(string path) => !string.IsNullOrWhiteSpace(path)
        && path.StartsWith("res://assets/", StringComparison.Ordinal)
        && !path.Contains("..", StringComparison.Ordinal);
}

public sealed record MinigameCatalogEntry(
    string Id,
    string Group,
    string Title,
    string Description,
    string Image)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id)
            || string.IsNullOrWhiteSpace(Group)
            || string.IsNullOrWhiteSpace(Title)
            || string.IsNullOrWhiteSpace(Description)
            || !FirstGameGuideConfig.IsSafeAssetPath(Image))
            throw new ArgumentException("Invalid minigame catalog entry.");
    }
}

public static class MinigameCatalogValidator
{
    public static void Validate(IReadOnlyList<MinigameCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
            throw new ArgumentException("Minigame catalog cannot be empty.");
        foreach (MinigameCatalogEntry entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry);
            entry.Validate();
        }
        if (entries.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count() != entries.Count)
            throw new ArgumentException("Minigame catalog IDs must be unique.");
    }
}
