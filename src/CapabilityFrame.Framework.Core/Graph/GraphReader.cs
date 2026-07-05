using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Core.Serialization;

namespace CapabilityFrame.Framework.Core.Graph;

public sealed class GraphReader
{
    private readonly GraphSnapshot _snapshot;
    private readonly IGraphPayloadJson _json;

    public GraphReader(GraphSnapshot snapshot, IGraphPayloadJson? json = null)
    {
        _snapshot = snapshot;
        _json = json ?? new GraphPayloadJson();
    }

    public TypedNodeQuery<TPayload> Of<TPayload>()
        where TPayload : IGraphPayload
    {
        var nodes = _snapshot.Nodes
            .Where(node => string.Equals(node.Kind, TPayload.Kind, StringComparison.Ordinal)
                && string.Equals(node.SchemaVersion, TPayload.SchemaVersion, StringComparison.Ordinal))
            .Select(node => new TypedNode<TPayload>(
                node,
                _json.Deserialize<TPayload>(node.PayloadJson)))
            .ToArray();

        return new TypedNodeQuery<TPayload>(nodes);
    }
}

public sealed class TypedNodeQuery<TPayload>
    where TPayload : IGraphPayload
{
    private readonly IReadOnlyList<TypedNode<TPayload>> _nodes;

    public TypedNodeQuery(IReadOnlyList<TypedNode<TPayload>> nodes)
    {
        _nodes = nodes;
    }

    public IReadOnlyList<TypedNode<TPayload>> ToArray() => _nodes.ToArray();

    public TypedNodeQuery<TPayload> Where(Func<TypedNode<TPayload>, bool> predicate)
    {
        return new TypedNodeQuery<TPayload>(_nodes.Where(predicate).ToArray());
    }

    public TypedNodeQuery<TPayload> Accepted()
    {
        return Where(node => node.Status is NodeStatus.Accepted or NodeStatus.Final);
    }

    public TypedNodeQuery<TPayload> Proposed()
    {
        return Where(node => node.Status == NodeStatus.Proposed);
    }

    public TypedNode<TPayload>? LatestOrDefault()
    {
        return _nodes
            .OrderBy(node => node.CreatedAt)
            .LastOrDefault();
    }

    public TypedNode<TPayload> Latest()
    {
        return LatestOrDefault()
            ?? throw new InvalidOperationException($"No {typeof(TPayload).Name} nodes were found.");
    }
}

public static class GraphSnapshotExtensions
{
    public static GraphReader ReadTyped(this GraphSnapshot snapshot, IGraphPayloadJson? json = null)
    {
        return new GraphReader(snapshot, json);
    }
}

