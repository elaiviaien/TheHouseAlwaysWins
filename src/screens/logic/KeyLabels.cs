using System.Text.RegularExpressions;

namespace House.Screens.Logic;

public static class KeyLabels
{
    public static string Display(string key) => key switch
    {
        "Escape" => "Esc",
        "Left" => "←",
        "Right" => "→",
        "Up" => "↑",
        "Down" => "↓",
        "Backspace" => "Bksp",
        "Pageup" => "PgUp",
        "Pagedown" => "PgDn",
        "Insert" => "Ins",
        "Delete" => "Del",
        _ => key.StartsWith("Key", StringComparison.Ordinal) ? key[3..] : key
    };

    public static string Format(string text, PlayerSettings settings, SettingsConfig config)
    {
        var tokens = config.Defaults.Keys.ToDictionary(
            item => Display(item.Value),
            item => Display(settings.Keys[item.Key]));
        return Regex.Replace(
            text.Replace("стрілка", "←/→", StringComparison.Ordinal),
            @"\b(?:Space|Enter|Esc|F10|[A-Z])\b|[←→]|\b1/2/3\b|(?<=· )1/2\b|(?<=· )[123]\b(?!/)",
            match => string.Join("/", match.Value.Split('/').Select(key => tokens.GetValueOrDefault(key, key))));
    }
}
