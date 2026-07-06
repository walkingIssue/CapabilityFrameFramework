using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime.Execution;

namespace CapabilityFrame.Framework.Runtime.Stores;

public interface IRuntimeStore
{
    RuntimeStoreMode Mode { get; }
    FrameworkSession Start(StartSessionRequest request);
    RuntimeSessionState GetState(string sessionId);
    RuntimeSnapshot Snapshot(string sessionId);
    void Save(RuntimeSessionState state);
}

public sealed class InMemoryRuntimeStore : IRuntimeStore
{
    private readonly Dictionary<string, RuntimeSessionState> _sessions = new(StringComparer.Ordinal);

    public RuntimeStoreMode Mode => RuntimeStoreMode.InMemory;

    public FrameworkSession Start(StartSessionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SessionId))
        {
            throw new ArgumentException("Session id is required.", nameof(request));
        }

        if (_sessions.ContainsKey(request.SessionId))
        {
            throw new InvalidOperationException($"Session '{request.SessionId}' already exists.");
        }

        var now = DateTimeOffset.UtcNow;
        var session = new FrameworkSession(
            request.SessionId,
            1,
            "Active",
            request.InitialUserQuery,
            now,
            now,
            request.AuditMode);
        _sessions.Add(request.SessionId, new RuntimeSessionState(
            session,
            request.InitialNodes.ToList(),
            request.InitialEdges.ToList(),
            request.InitialWorkItems.ToList()));
        return session;
    }

    public RuntimeSessionState GetState(string sessionId)
    {
        return _sessions.TryGetValue(sessionId, out var state)
            ? state
            : throw new KeyNotFoundException($"Session '{sessionId}' was not found.");
    }

    public RuntimeSnapshot Snapshot(string sessionId)
    {
        return GetState(sessionId).Snapshot();
    }

    public void Save(RuntimeSessionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _sessions[state.Session.Id] = state;
    }
}

public sealed class RuntimeSessionState
{
    public RuntimeSessionState(
        FrameworkSession session,
        List<GraphNode> nodes,
        List<GraphEdge> edges,
        List<WorkItem> workItems)
    {
        Session = session;
        Nodes = nodes;
        Edges = edges;
        WorkItems = workItems;
    }

    public FrameworkSession Session { get; private set; }
    public List<GraphNode> Nodes { get; }
    public List<GraphEdge> Edges { get; }
    public List<WorkItem> WorkItems { get; }
    public List<CapabilityFrameEnvelope> Frames { get; } = [];
    public List<ModelArtifact> Artifacts { get; } = [];
    public List<InteractionSpec> InteractionSpecs { get; } = [];
    public List<UserSubmission> UserSubmissions { get; } = [];
    public List<StateEvent> StateEvents { get; } = [];
    public List<TraceRecord> Trace { get; } = [];
    public List<ReadModelPatch> ReadModelPatches { get; } = [];
    public bool DebugPauseRequested { get; private set; }

    public GraphSnapshot Graph => new(
        Session.Id,
        Session.Revision,
        Nodes.ToArray(),
        Edges.ToArray());

    public WorkItem? NextOpenWorkItem()
    {
        return WorkItems
            .Where(work => work.Status == WorkItemStatus.Open)
            .OrderBy(work => work.CreatedAt)
            .FirstOrDefault();
    }

    public void ReplaceWorkItem(WorkItem workItem)
    {
        var index = WorkItems.FindIndex(existing => string.Equals(existing.Id, workItem.Id, StringComparison.Ordinal));
        if (index < 0)
        {
            WorkItems.Add(workItem);
            return;
        }

        WorkItems[index] = workItem;
    }

    public StateEvent AddEvent(StateEventDraft draft)
    {
        var nextRevision = Session.Revision + 1;
        var now = DateTimeOffset.UtcNow;
        var stateEvent = new StateEvent(
            $"event_{StateEvents.Count + 1}",
            Session.Id,
            Session.Revision,
            nextRevision,
            draft.EventType,
            draft.PayloadJson,
            draft.SourceFrameId,
            draft.SourceArtifactId,
            draft.SourceInteractionSpecId,
            draft.SourceSubmissionId,
            draft.EvidenceRecordIds,
            now);
        StateEvents.Add(stateEvent);
        Session = Session with
        {
            Revision = nextRevision,
            UpdatedAt = now
        };
        return stateEvent;
    }

    public void RequestDebugPause()
    {
        DebugPauseRequested = true;
    }

    public bool ConsumeDebugPauseRequest()
    {
        var requested = DebugPauseRequested;
        DebugPauseRequested = false;
        return requested;
    }

    public RuntimeSnapshot Snapshot()
    {
        return new RuntimeSnapshot(
            Session,
            Graph,
            WorkItems.ToArray(),
            Frames.ToArray(),
            Artifacts.ToArray(),
            InteractionSpecs.ToArray(),
            UserSubmissions.ToArray(),
            StateEvents.ToArray(),
            Trace.ToArray(),
            ReadModelPatches.ToArray());
    }
}
