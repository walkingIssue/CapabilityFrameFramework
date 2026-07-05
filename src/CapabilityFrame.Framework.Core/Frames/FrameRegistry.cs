using CapabilityFrame.Framework.Abstractions.Frames;

namespace CapabilityFrame.Framework.Core.Frames;

public interface IFrameRegistry
{
    IReadOnlyCollection<ICapabilityFrameDefinition> Definitions { get; }
    void Register(ICapabilityFrameDefinition definition);
    TDefinition Resolve<TDefinition>(string workItemKind)
        where TDefinition : class, ICapabilityFrameDefinition;
    ICapabilityFrameDefinition Resolve(string workItemKind);
    bool TryResolve(string workItemKind, out ICapabilityFrameDefinition definition);
}

public sealed class FrameRegistry : IFrameRegistry
{
    private readonly Dictionary<string, ICapabilityFrameDefinition> _definitions = new(StringComparer.Ordinal);

    public IReadOnlyCollection<ICapabilityFrameDefinition> Definitions => _definitions.Values.ToArray();

    public void Register(ICapabilityFrameDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.WorkItemKind))
        {
            throw new ArgumentException("Frame definition work item kind is required.", nameof(definition));
        }

        if (_definitions.TryGetValue(definition.WorkItemKind, out var existing)
            && existing.GetType() != definition.GetType())
        {
            throw new InvalidOperationException(
                $"Work item kind '{definition.WorkItemKind}' is already registered by {existing.GetType().FullName}.");
        }

        _definitions[definition.WorkItemKind] = definition;
    }

    public TDefinition Resolve<TDefinition>(string workItemKind)
        where TDefinition : class, ICapabilityFrameDefinition
    {
        return Resolve(workItemKind) as TDefinition
            ?? throw new InvalidOperationException($"Frame for '{workItemKind}' is not a {typeof(TDefinition).Name}.");
    }

    public ICapabilityFrameDefinition Resolve(string workItemKind)
    {
        return TryResolve(workItemKind, out var definition)
            ? definition
            : throw new KeyNotFoundException($"No frame definition registered for work item kind '{workItemKind}'.");
    }

    public bool TryResolve(string workItemKind, out ICapabilityFrameDefinition definition)
    {
        return _definitions.TryGetValue(workItemKind, out definition!);
    }
}

