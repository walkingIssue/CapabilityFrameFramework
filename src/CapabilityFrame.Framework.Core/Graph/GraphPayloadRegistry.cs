using CapabilityFrame.Framework.Abstractions.Graph;

namespace CapabilityFrame.Framework.Core.Graph;

public interface IGraphPayloadRegistry
{
    IReadOnlyCollection<PayloadDescriptor> Payloads { get; }
    void Register<TPayload>() where TPayload : IGraphPayload;
    PayloadDescriptor Resolve(string kind, string schemaVersion);
    bool TryResolve(string kind, string schemaVersion, out PayloadDescriptor descriptor);
}

public sealed class GraphPayloadRegistry : IGraphPayloadRegistry
{
    private readonly Dictionary<(string Kind, string SchemaVersion), PayloadDescriptor> _payloads = new();

    public IReadOnlyCollection<PayloadDescriptor> Payloads => _payloads.Values.ToArray();

    public void Register<TPayload>()
        where TPayload : IGraphPayload
    {
        var descriptor = new PayloadDescriptor(
            TPayload.Kind,
            TPayload.SchemaVersion,
            typeof(TPayload));
        var key = (descriptor.Kind, descriptor.SchemaVersion);
        if (_payloads.TryGetValue(key, out var existing)
            && existing.PayloadType != descriptor.PayloadType)
        {
            throw new InvalidOperationException(
                $"Payload kind '{descriptor.Kind}' version '{descriptor.SchemaVersion}' is already registered by {existing.PayloadType.FullName}.");
        }

        _payloads[key] = descriptor;
    }

    public PayloadDescriptor Resolve(string kind, string schemaVersion)
    {
        return TryResolve(kind, schemaVersion, out var descriptor)
            ? descriptor
            : throw new KeyNotFoundException($"No payload registered for kind '{kind}' version '{schemaVersion}'.");
    }

    public bool TryResolve(string kind, string schemaVersion, out PayloadDescriptor descriptor)
    {
        return _payloads.TryGetValue((kind, schemaVersion), out descriptor!);
    }
}

