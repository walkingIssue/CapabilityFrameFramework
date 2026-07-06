using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Hooks;

public enum RuntimeHookPhase
{
    BeforeFrameDispatch,
    AfterActorOutputReceived,
    AfterOutputValidation,
    AfterArtifactValidated,
    BeforeReduction,
    AfterReduction,
    BeforeFlow,
    AfterFlow,
    AfterTraceCommitted
}

public enum RuntimeHookAccess
{
    ReadOnly,
    ProposeDirectives
}

public sealed record RuntimeHookContext(
    RuntimeHookPhase Phase,
    RuntimeHookAccess Access,
    FrameworkSession Session,
    GraphSnapshot? Graph,
    WorkItem? WorkItem,
    CapabilityFrameEnvelope? Frame,
    ModelArtifact? Artifact,
    InteractionSpec? InteractionSpec,
    UserSubmission? Submission,
    StateEvent? StateEvent,
    IReadOnlyList<TraceRecord> Trace,
    RuntimeHookPayload? Payload = null);

public sealed record RuntimeHookPayload(
    string Kind,
    string Json);

public sealed record RuntimeHookResult(
    IReadOnlyList<HookDirective> Directives,
    IReadOnlyList<ReadModelPatch> ReadModelPatches,
    bool PauseRuntime = false)
{
    public static RuntimeHookResult Empty { get; } = new([], []);
}

public sealed record HookDirective(
    string Id,
    HookDirectiveKind Kind,
    string PayloadJson,
    string Rationale,
    IReadOnlyList<TraceSubject> Causes);

public enum HookDirectiveKind
{
    AddWorkItem,
    BlockWorkItem,
    SupersedeWorkItem,
    AugmentFrameContext,
    ReplacePromptDraft,
    RequestUserInteraction,
    StopPath,
    EmitTraceAttribute
}

public interface IRuntimeHook
{
    string Id { get; }
    IReadOnlyList<RuntimeHookPhase> Phases { get; }

    ValueTask<RuntimeHookResult> HandleAsync(
        RuntimeHookContext context,
        CancellationToken cancellationToken = default);
}
