using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Tracing;

public sealed record TraceSubject(
    TraceSubjectKind Kind,
    string Id);

public enum TraceSubjectKind
{
    Session,
    WorkItem,
    CapabilityFrame,
    ModelArtifact,
    InteractionSpec,
    UserSubmission,
    StateEvent,
    GraphNode,
    GraphEdge,
    EvidenceRecord,
    ProviderCall
}

public sealed record TraceRecord(
    string Id,
    string SessionId,
    int Revision,
    TraceSubject Subject,
    TraceAction Action,
    string Summary,
    IReadOnlyList<TraceSubject> Causes,
    IReadOnlyDictionary<string, string> Attributes,
    DateTimeOffset CreatedAt);

public enum TraceAction
{
    Created,
    Dispatched,
    Received,
    Validated,
    Presented,
    Submitted,
    Reduced,
    Mutated,
    Routed,
    Closed,
    Rejected,
    Superseded,
    Observed
}

public sealed record TraceHookContext(
    FrameworkSession Session,
    TraceRecord Record,
    CapabilityFrameEnvelope? Frame,
    WorkItem? WorkItem,
    ModelArtifact? Artifact,
    InteractionSpec? InteractionSpec,
    UserSubmission? Submission,
    StateEvent? StateEvent,
    GraphSnapshot? Graph);

public interface ITraceHook
{
    string Id { get; }
    ValueTask OnTraceAsync(TraceHookContext context, CancellationToken cancellationToken = default);
}

public interface ITraceReader
{
    ValueTask<IReadOnlyList<TraceRecord>> ReadSessionAsync(
        string sessionId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<TraceRecord>> ReadSubjectAsync(
        TraceSubject subject,
        CancellationToken cancellationToken = default);
}
