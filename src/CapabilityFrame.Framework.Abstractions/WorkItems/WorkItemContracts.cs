namespace CapabilityFrame.Framework.Abstractions.WorkItems;

public sealed record PlanningWorkItem(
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
    DateTimeOffset? ClosedAt);

public enum WorkItemStatus
{
    Open,
    Blocked,
    InProgress,
    WaitingForUser,
    Reduced,
    Closed,
    Superseded,
    Rejected
}

