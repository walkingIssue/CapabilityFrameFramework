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
        return ReadyOpenWorkItems(1).FirstOrDefault();
    }

    public IReadOnlyList<WorkItem> ReadyOpenWorkItems(int maxCount)
    {
        if (maxCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCount), "Max count must be greater than zero.");
        }

        return WorkItems
            .Where(work => work.Status == WorkItemStatus.Open)
            .Where(IsWorkItemReady)
            .OrderBy(work => work.CreatedAt)
            .ThenBy(work => work.Schedule?.GroupId)
            .ThenBy(work => work.Schedule?.LaneId)
            .Take(maxCount)
            .ToArray();
    }

    public bool HasOpenWorkWaitingForDependencies()
    {
        return WorkItems.Any(work =>
            work.Status == WorkItemStatus.Open &&
            !IsWorkItemReady(work));
    }

    public bool IsWorkItemReady(WorkItem workItem)
    {
        return NodeDependenciesSatisfied(workItem) &&
            WorkItemDependenciesSatisfied(workItem);
    }

    private bool NodeDependenciesSatisfied(WorkItem workItem)
    {
        if (workItem.DependsOnNodeIds.Count == 0)
        {
            return true;
        }

        var acceptedNodeIds = Nodes
            .Where(node => node.Status is NodeStatus.Accepted or NodeStatus.Final)
            .Select(node => node.Id)
            .ToHashSet(StringComparer.Ordinal);
        return workItem.DependsOnNodeIds.All(acceptedNodeIds.Contains);
    }

    private bool WorkItemDependenciesSatisfied(WorkItem workItem)
    {
        var dependencyIds = workItem.Schedule?.DependsOnWorkItemIds ?? [];
        if (dependencyIds.Count == 0)
        {
            return true;
        }

        var closedDependencyCount = dependencyIds.Count(id =>
            WorkItems.Any(work =>
                string.Equals(work.Id, id, StringComparison.Ordinal) &&
                work.Status == WorkItemStatus.Closed));
        return workItem.Schedule?.JoinPolicy switch
        {
            WorkItemJoinPolicy.Any => closedDependencyCount > 0,
            WorkItemJoinPolicy.Quorum => closedDependencyCount >= Math.Max(1, workItem.Schedule.DependencyQuorum ?? dependencyIds.Count),
            _ => closedDependencyCount == dependencyIds.Count
        };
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
