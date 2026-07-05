using CapabilityFrame.Framework.Abstractions.Flow;

namespace CapabilityFrame.Framework.Core.Flow;

public interface IFrameFlowRegistry
{
    IReadOnlyList<IFrameFlowRule> OrderedRules { get; }
    void Add(IFrameFlowRule rule);
}

public sealed class FrameFlowRegistry : IFrameFlowRegistry
{
    private readonly List<IFrameFlowRule> _rules = [];

    public IReadOnlyList<IFrameFlowRule> OrderedRules => _rules
        .OrderBy(rule => rule.Priority)
        .ThenBy(rule => rule.Id, StringComparer.Ordinal)
        .ToArray();

    public void Add(IFrameFlowRule rule)
    {
        if (_rules.Any(existing => string.Equals(existing.Id, rule.Id, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"Frame flow rule '{rule.Id}' is already registered.");
        }

        _rules.Add(rule);
    }
}

