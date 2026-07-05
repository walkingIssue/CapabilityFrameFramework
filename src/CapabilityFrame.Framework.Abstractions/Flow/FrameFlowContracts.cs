using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Flow;

public sealed record FrameFlowContext(
    FrameworkSession Session,
    CapabilityFrameEnvelope CurrentFrame,
    WorkItem WorkItem,
    GraphSnapshot Graph,
    ModelArtifact? Artifact,
    IReadOnlyList<WorkItem> OpenWorkItems,
    IReadOnlyList<FrameFlowIntentView> Intents);

public sealed record FrameFlowIntentView(
    string Intent,
    string? SourceNodeId,
    string? Rationale,
    IReadOnlyDictionary<string, string> Properties);

public sealed record FrameFlowDecision(
    string RuleId,
    FrameFlowDecisionKind Kind,
    string Rationale,
    IReadOnlyList<WorkItem> WorkItemsToAdd);

public enum FrameFlowDecisionKind
{
    NoOp,
    AddWork,
    BlockWork,
    SupersedeWork,
    StopForUser,
    ClosePath
}

public interface IFrameFlowRule
{
    string Id { get; }
    int Priority { get; }
    bool Applies(FrameFlowContext context);
    FrameFlowDecision Evaluate(FrameFlowContext context);
}
