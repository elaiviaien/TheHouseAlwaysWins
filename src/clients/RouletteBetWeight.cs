using House.Core.Modes;

namespace House.Clients;

public sealed record RouletteBetWeight(string Type, int Weight)
{
    public RouletteBetType BetType => Enum.TryParse(Type, out RouletteBetType parsed) && Enum.IsDefined(parsed)
        ? parsed
        : throw new ArgumentException($"Unknown roulette bet type: {Type}");
}
