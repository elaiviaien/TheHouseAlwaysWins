using House.Core;

namespace House.Core.Checks;

internal sealed class KeepOrderRandom : IRandom
{
    public List<int> Bounds { get; } = new();

    public int NextInt(int exclusiveMax)
    {
        Bounds.Add(exclusiveMax);
        return exclusiveMax - 1;
    }
}
