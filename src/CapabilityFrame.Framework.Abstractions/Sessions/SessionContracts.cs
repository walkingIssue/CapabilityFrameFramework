namespace CapabilityFrame.Framework.Abstractions.Sessions;

public enum WorkflowAuditMode
{
    ResultGraphOnly,
    AgentExecutionTrace,
    DebugStepThrough
}

public sealed record FrameworkSession(
    string Id,
    int Revision,
    string Status,
    string? InitialUserQuery,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    WorkflowAuditMode AuditMode = WorkflowAuditMode.ResultGraphOnly);
