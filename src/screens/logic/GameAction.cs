using System.Text.Json.Serialization;

namespace House.Screens.Logic;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GameAction
{
    Advance,
    Pause,
    Peek,
    Swap,
    Left,
    Right,
    Stack1,
    Stack2,
    Stack3,
    Restart,
    Menu,
    Confirm,
    Continue,
    Settings
}
