using System;
using System.Linq;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Core.Reducers;
using Generated.CodingAgent.Tools.Debug;

namespace Generated.CodingAgent.Frames.Debug;

public sealed record CodingIntakeFrameDebugContext(string Goal, string InitialUserQuery, string ModuleId);

public sealed class CodingIntakeFrameDebug : CapabilityFrameDefinition<CodingIntakeFrameDebugContext, InteractionSpecOutput>
{
    private static readonly string[] AllowedPrimitives =
    [
        "CodingTaskDirectionCards"
    ];

    private const string SystemPromptTemplate = """
        [PromptLayer:L5Kernel]
        You are operating inside a capability-frame runtime.
        Emit only the contracted artifact; never mutate state directly.

        [PromptLayer:L4World]
        This workflow helps a coding agent turn vague repository work into an auditable implementation path.

        [PromptLayer:L3Duty]
        You are the intake frame. Decide which implementation direction should be developed first.

        [PromptLayer:L1Capabilities]
        Available model tools:
        - BuildCodingTaskDirectionCards: Builds implementation direction cards from repository context.

        Allowed user-interface primitives:
        - CodingTaskDirectionCards

        Output contract:
        - Artifact kind: CodingDirectionInteraction
        - Return one valid InteractionSpecOutput JSON object.
        - Every component primitiveName must be one of the allowed user-interface primitives.
        """;

    private const string UserPromptTemplate = """
        [PromptLayer:L0UserInterjection]
        Current user request: {{goal}}
        Initial session prompt: {{initialUserQuery}}
        """;

    public override string Id => "coding.intake.debug";
    public override string WorkItemKind => "coding.intake";
    public override ActorKind Actor => ActorKind.SmallModel;

    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability(BuildCodingTaskDirectionCardsToolDebug.Name)],
        AllowedPrimitives.Select(name => new InteractionPrimitiveCapability(name)).ToArray(),
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskWork);

    public override OutputContract<InteractionSpecOutput> OutputContract { get; } = new(
        ArtifactKind: "CodingDirectionInteraction",
        AllowedPrimitiveNames: AllowedPrimitives,
        RequiresStoredInteractionSpec: true,
        LocksSideEffectPayload: false);

    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: true,
        RequiresUserInteraction: true,
        ClosesFrameOnValidArtifact: false);

    public override CodingIntakeFrameDebugContext BuildContext(FrameExecutionContext context)
    {
        return new CodingIntakeFrameDebugContext(
            context.WorkItem.Goal,
            context.Session.InitialUserQuery ?? string.Empty,
            "coding.agent.workflow");
    }

    public override PromptSpec BuildPrompt(CodingIntakeFrameDebugContext context)
    {
        return new PromptSpec(
            ApplyTemplate(SystemPromptTemplate, context),
            ApplyTemplate(UserPromptTemplate, context));
    }

    public override ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<InteractionSpecOutput> artifact)
    {
        var batch = new ReducerBatchBuilder(context.Session.Id, context.Session.Revision);
        batch.AddInteractionSpec(
            artifact.Output.Intent,
            artifact.Output.Components
                .Select(component => new InteractionComponent(
                    component.Id,
                    component.PrimitiveName,
                    component.ParamsJson,
                    component.Presentation))
                .ToArray());
        batch.AddEvent(
            "coding.intake.debug.artifact_reduced",
            artifact.Envelope.NormalizedJson ?? artifact.Envelope.RawJson,
            sourceFrameId: context.Frame.Id,
            sourceArtifactId: artifact.Envelope.Id);
        return batch.Build();
    }

    private static string ApplyTemplate(string template, CodingIntakeFrameDebugContext context)
    {
        return template
            .Replace("{{goal}}", context.Goal, StringComparison.Ordinal)
            .Replace("{{initialUserQuery}}", context.InitialUserQuery, StringComparison.Ordinal)
            .Replace("{{moduleId}}", context.ModuleId, StringComparison.Ordinal);
    }
}
