using House.Core;

namespace House.Core.Checks;

internal sealed class InvalidIndexRandom : IRandom
{
    private readonly int _index;

    public InvalidIndexRandom(int index)
    {
        _index = index;
    }

    public int NextInt(int exclusiveMax)
    {
        return _index;
    }
}
