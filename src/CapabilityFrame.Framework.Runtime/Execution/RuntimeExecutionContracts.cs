using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Runtime.Execution;

public sealed record StartSessionRequest(
    string SessionId,
    string? InitialUserQuery,
    IReadOnlyList<GraphNode> InitialNodes,
    IReadOnlyList<GraphEdge> InitialEdges,
    IReadOnlyList<WorkItem> InitialWorkItems,
    WorkflowAuditMode AuditMode = WorkflowAuditMode.ResultGraphOnly);

public sealed record RuntimeTurnResult(
    RuntimeRunStatus Status,
    string SessionId,
    int TurnsExecuted,
    string? Message,
    RuntimeSnapshot Snapshot);

public enum RuntimeRunStatus
{
    NoOpenWork,
    WaitingForUser,
    WaitingForDependencies,
    ReadyBatchCompleted,
    BlockedNoFrame,
    BlockedNoActor,
    ArtifactRejected,
    DebugPaused,
    MaxTurnsReached
}

public sealed record RuntimeSnapshot(
    FrameworkSession Session,
    GraphSnapshot Graph,
    IReadOnlyList<WorkItem> WorkItems,
    IReadOnlyList<CapabilityFrameEnvelope> Frames,
    IReadOnlyList<ModelArtifact> Artifacts,
    IReadOnlyList<InteractionSpec> InteractionSpecs,
    IReadOnlyList<UserSubmission> UserSubmissions,
    IReadOnlyList<StateEvent> StateEvents,
    IReadOnlyList<TraceRecord> Trace,
    IReadOnlyList<ReadModelPatch> ReadModelPatches);
