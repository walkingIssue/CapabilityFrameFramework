namespace CapabilityFrame.Framework.Abstractions.WorkItems;

public sealed record WorkItem(
    string Id,
    string SessionId,
    string Kind,
    WorkItemStatus Status,
    string Goal,
    int CreatedAtRevision,
    IReadOnlyList<string> DependsOnNodeIds,
    string? SourceNodeId,
    string? SourceFrameId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? ClosedAt,
    WorkItemSchedule? Schedule = null);

public sealed record WorkItemSchedule
{
    public WorkItemSchedule()
        : this(null, null, [], WorkItemExecutionKind.Foreground, WorkItemJoinPolicy.All, null)
    {
    }

    public WorkItemSchedule(
        string? groupId = null,
        string? laneId = null,
        IReadOnlyList<string>? dependsOnWorkItemIds = null,
        WorkItemExecutionKind executionKind = WorkItemExecutionKind.Foreground,
        WorkItemJoinPolicy joinPolicy = WorkItemJoinPolicy.All,
        int? dependencyQuorum = null)
    {
        GroupId = groupId;
        LaneId = laneId;
        DependsOnWorkItemIds = dependsOnWorkItemIds ?? [];
        ExecutionKind = executionKind;
        JoinPolicy = joinPolicy;
        DependencyQuorum = dependencyQuorum;
    }

    public string? GroupId { get; init; }
    public string? LaneId { get; init; }
    public IReadOnlyList<string> DependsOnWorkItemIds { get; init; }
    public WorkItemExecutionKind ExecutionKind { get; init; }
    public WorkItemJoinPolicy JoinPolicy { get; init; }
    public int? DependencyQuorum { get; init; }
}

public enum WorkItemExecutionKind
{
    Foreground,
    Background,
    LongHorizon
}

public enum WorkItemJoinPolicy
{
    All,
    Any,
    Quorum
}

public enum WorkItemStatus
{
    Open,
    Blocked,
    InProgress,
    WaitingForDependencies,
    WaitingForJoin,
    WaitingForUser,
    Reduced,
    Closed,
    Superseded,
    Rejected,
    Failed,
    TimedOut
}
