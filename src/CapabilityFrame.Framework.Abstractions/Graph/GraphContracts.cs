namespace CapabilityFrame.Framework.Abstractions.Graph;

public sealed record GraphSnapshot(
    string SessionId,
    int Revision,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges);

public sealed record GraphNode(
    string Id,
    string SessionId,
    string Kind,
    string SchemaVersion,
    string PayloadJson,
    NodeAuthority Authority,
    NodeStatus Status,
    IReadOnlyList<string> SourceArtifactIds,
    IReadOnlyList<string> SourceSubmissionIds,
    IReadOnlyList<string> EvidenceRecordIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record GraphEdge(
    string Id,
    string SessionId,
    string FromNodeId,
    string ToNodeId,
    string Kind,
    string? PayloadJson,
    DateTimeOffset CreatedAt);

public enum NodeAuthority
{
    UserStated,
    UserConfirmed,
    ModelProposed,
    HarnessDerived,
    ProviderDerived,
    ExternalConfirmed
}

public enum NodeStatus
{
    Proposed,
    Accepted,
    NeedsConfirmation,
    Rejected,
    Superseded,
    Final,
    Terminated,
    Conflict
}

public interface IGraphPayload
{
    static abstract string Kind { get; }
    static abstract string SchemaVersion { get; }
}

public sealed record TypedNode<TPayload>(
    GraphNode Envelope,
    TPayload Payload)
    where TPayload : IGraphPayload
{
    public string Id => Envelope.Id;
    public NodeAuthority Authority => Envelope.Authority;
    public NodeStatus Status => Envelope.Status;
    public DateTimeOffset CreatedAt => Envelope.CreatedAt;
}

public sealed record PayloadDescriptor(
    string Kind,
    string SchemaVersion,
    Type PayloadType);

