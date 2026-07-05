using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Reducers;

public sealed record ReducerResult(
    IReadOnlyList<StateEventDraft> Events,
    IReadOnlyList<GraphMutation> GraphMutations,
    IReadOnlyList<InteractionSpecDraft> InteractionSpecs,
    IReadOnlyList<WorkItemMutation> WorkItemMutations,
    IReadOnlyList<FrameFlowIntent> FlowIntents)
{
    public static ReducerResult Empty { get; } = new([], [], [], [], []);
}

public abstract record GraphMutation;

public sealed record AddGraphNode(GraphNode Node) : GraphMutation;

public sealed record UpdateGraphNode(GraphNode Node) : GraphMutation;

public sealed record AddGraphEdge(GraphEdge Edge) : GraphMutation;

public abstract record WorkItemMutation;

public sealed record AddWorkItem(PlanningWorkItem WorkItem) : WorkItemMutation;

public sealed record UpdateWorkItem(PlanningWorkItem WorkItem) : WorkItemMutation;

public sealed record FrameFlowIntent(
    string Intent,
    string? SourceNodeId,
    string? Rationale,
    IReadOnlyDictionary<string, string> Properties);
