namespace CapabilityFrame.Framework.Core.Ids;

public interface IIdGenerator
{
    string NewId(string prefix);
}

public sealed class GuidIdGenerator : IIdGenerator
{
    public string NewId(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            throw new ArgumentException("Id prefix is required.", nameof(prefix));
        }

        return $"{prefix}_{Guid.NewGuid():N}";
    }
}

public sealed class SequentialIdGenerator : IIdGenerator
{
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);

    public string NewId(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            throw new ArgumentException("Id prefix is required.", nameof(prefix));
        }

        _counters[prefix] = _counters.TryGetValue(prefix, out var next)
            ? next + 1
            : 1;
        return $"{prefix}_{_counters[prefix]}";
    }
}

