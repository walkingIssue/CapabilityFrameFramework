using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Frames;

public sealed record CapabilityFrameEnvelope(
    string Id,
    string SessionId,
    int CreatedAtRevision,
    string WorkItemId,
    string WorkItemKind,
    ActorKind ActiveActor,
    string Goal,
    string LocalContextJson,
    CapabilityManifest Manifest,
    OutputContract OutputContract,
    TransitionPolicy TransitionPolicy,
    FrameStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt);

public enum FrameStatus
{
    Created,
    Dispatched,
    ArtifactReceived,
    Validated,
    InteractionPresented,
    UserSubmitted,
    Reduced,
    Deferred,
    Closed,
    Rejected,
    Superseded,
    Expired
}

public enum ActorKind
{
    User,
    SmallModel,
    StrongResearchModel,
    Harness
}

public sealed record CapabilityManifest(
    IReadOnlyList<ModelToolCapability> ModelTools,
    IReadOnlyList<InteractionPrimitiveCapability> InteractionPrimitives,
    ProviderAccessPolicy ProviderAccess,
    RiskPolicy RiskPolicy);

public sealed record ModelToolCapability(string Name);

public sealed record InteractionPrimitiveCapability(string Name);

public enum ProviderAccessPolicy
{
    None,
    SearchLookupAllowed,
    DomainToolsAllowed
}

public enum RiskPolicy
{
    LowRiskWork,
    ConfirmationBoundary,
    ExternalSideEffectBoundary
}

public sealed record OutputContract(
    string ArtifactKind,
    string ContractVersion,
    IReadOnlyList<string> AllowedPrimitiveNames,
    bool RequiresStoredInteractionSpec,
    bool LocksSideEffectPayload);

public sealed record OutputContract<TOutput>(
    string ArtifactKind,
    IReadOnlyList<string> AllowedPrimitiveNames,
    bool RequiresStoredInteractionSpec,
    bool LocksSideEffectPayload)
    where TOutput : IFrameOutput
{
    public string ContractVersion => TOutput.ContractVersion;

    public OutputContract ToUntyped() => new(
        ArtifactKind,
        ContractVersion,
        AllowedPrimitiveNames,
        RequiresStoredInteractionSpec,
        LocksSideEffectPayload);
}

public sealed record TransitionPolicy(
    bool MayReduce,
    bool RequiresUserInteraction,
    bool ClosesFrameOnValidArtifact);

public interface IFrameOutput
{
    static abstract string ContractVersion { get; }
}

public sealed record PromptSpec(
    string SystemInstructions,
    string UserPrompt);

public sealed record GraphSliceSpec(
    IReadOnlyList<string> NodeKinds,
    IReadOnlyList<NodeStatus> NodeStatuses,
    IReadOnlyList<string> EdgeKinds,
    bool IncludeOpenWorkItems,
    int TraceWindow)
{
    public static GraphSliceSpec All { get; } = new([], [], [], true, 32);
}

public sealed record FrameInvocationPacket(
    string FrameId,
    string FrameDefinitionId,
    string WorkItemId,
    string WorkItemKind,
    ActorKind Actor,
    CapabilityManifest Manifest,
    OutputContract OutputContract,
    GraphSliceSpec GraphSliceSpec,
    GraphSnapshot GraphSlice,
    IReadOnlyList<WorkItem> OpenWorkItems,
    IReadOnlyList<GraphNode> ActiveConstraintNodes,
    string LocalContextJson,
    PromptSpec Prompt);

public interface IGraphSliceFrameDefinition
{
    GraphSliceSpec GraphSlice { get; }
}

public sealed record FrameExecutionContext(
    FrameworkSession Session,
    WorkItem WorkItem,
    GraphSnapshot Graph,
    IReadOnlyList<WorkItem> OpenWorkItems,
    ParallelGroupContext? ParallelGroup = null);

public sealed record ParallelGroupContext(
    string? GroupId,
    string? EpochId,
    WorkItemJoinPolicy JoinPolicy,
    int? DependencyQuorum,
    IReadOnlyList<ParallelLaneResult> LaneResults);

public sealed record ParallelLaneResult(
    WorkItem WorkItem,
    CapabilityFrameEnvelope Frame,
    ModelArtifact Artifact,
    string? LaneId,
    string? ParentWorkItemId);

public sealed record FrameReductionContext(
    FrameworkSession Session,
    CapabilityFrameEnvelope Frame,
    WorkItem WorkItem,
    GraphSnapshot Graph);

public interface ICapabilityFrameDefinition
{
    string Id { get; }
    string WorkItemKind { get; }
    ActorKind Actor { get; }
    Type ContextType { get; }
    Type OutputType { get; }
    CapabilityManifest Manifest { get; }
    OutputContract UntypedOutputContract { get; }
    TransitionPolicy TransitionPolicy { get; }
}

public abstract class CapabilityFrameDefinition<TContext, TOutput> : ICapabilityFrameDefinition
    where TOutput : IFrameOutput
{
    public abstract string Id { get; }
    public abstract string WorkItemKind { get; }
    public abstract ActorKind Actor { get; }
    public Type ContextType => typeof(TContext);
    public Type OutputType => typeof(TOutput);
    public abstract CapabilityManifest Manifest { get; }
    public abstract OutputContract<TOutput> OutputContract { get; }
    public OutputContract UntypedOutputContract => OutputContract.ToUntyped();
    public abstract TransitionPolicy TransitionPolicy { get; }

    public abstract TContext BuildContext(FrameExecutionContext context);
    public abstract PromptSpec BuildPrompt(TContext context);
    public abstract ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<TOutput> artifact);
}
