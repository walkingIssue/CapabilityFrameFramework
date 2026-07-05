using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Core.Graph;
using CapabilityFrame.Framework.Core.Reducers;
using CapabilityFrame.Framework.StandardFrames.Payloads;

namespace CapabilityFrame.Framework.StandardFrames.ClarifyMissingIntent;

public sealed class ClarifyMissingIntentFrame
    : CapabilityFrameDefinition<MissingIntentContext, InteractionSpecOutput>
{
    private static readonly string[] AllowedPrimitives =
    [
        StandardPrimitiveNames.ExplanationText,
        StandardPrimitiveNames.DateRange,
        StandardPrimitiveNames.FreeformText
    ];

    public override string Id => "standard.clarify_missing_intent.v1";
    public override string WorkItemKind => StandardWorkItemKinds.ClarifyMissingIntent;
    public override ActorKind Actor => ActorKind.SmallModel;

    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability(StandardModelToolNames.EmitInteractionSpec)],
        AllowedPrimitives.Select(name => new InteractionPrimitiveCapability(name)).ToArray(),
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskWork);

    public override OutputContract<InteractionSpecOutput> OutputContract { get; } = new(
        ArtifactKind: StandardArtifactKinds.InteractionSpecProposal,
        AllowedPrimitiveNames: AllowedPrimitives,
        RequiresStoredInteractionSpec: true,
        LocksSideEffectPayload: false);

    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: false,
        RequiresUserInteraction: true,
        ClosesFrameOnValidArtifact: false);

    public override MissingIntentContext BuildContext(FrameExecutionContext context)
    {
        var sourceQuestion = string.IsNullOrWhiteSpace(context.WorkItem.SourceNodeId)
            ? null
            : context.Graph
                .ReadTyped()
                .Of<OpenQuestionPayload>()
                .Where(node => node.Id == context.WorkItem.SourceNodeId)
                .LatestOrDefault();

        return new MissingIntentContext(
            context.WorkItem.SourceNodeId,
            sourceQuestion?.Payload.QuestionKind ?? "missing_intent",
            sourceQuestion?.Payload.Prompt ?? context.WorkItem.Goal,
            AllowedPrimitives);
    }

    public override PromptSpec BuildPrompt(MissingIntentContext context)
    {
        var prompt = $$"""
            Create an interaction spec proposal that asks the user for the missing information named in local context.
            Return exactly one JSON object and no markdown.
            The current frame allows ExplanationText, DateRange, and FreeformText.
            Use the local context questionKind and prompt. Do not assume a fixed application domain.
            Use DateRange only when the questionKind or prompt is explicitly asking for a date range or time window.
            Use exactly one FreeformText component for other missing load-bearing work context.
            Do not ask for credentials, payment, exact home address, passport data, or sensitive personal data unless a future frame explicitly authorizes it.

            Local context:
            {
              "questionNodeId": "{{context.QuestionNodeId}}",
              "questionKind": "{{context.QuestionKind}}",
              "prompt": "{{context.Prompt}}"
            }

            Required JSON shape:
            {
              "intent": "clarify_missing_intent",
              "components": [
                {
                  "id": "explain_missing_intent",
                  "primitiveName": "ExplanationText",
                  "paramsJson": "{\"text\":\"I need this before I can safely continue.\"}"
                },
                {
                  "id": "questionKind from local context",
                  "primitiveName": "DateRange or FreeformText",
                  "paramsJson": "{\"label\":\"Prompt from local context\"}"
                }
              ]
            }
            """;

        return new PromptSpec(
            "You are running inside a capability-frame framework. Emit only the allowed interaction primitives.",
            prompt);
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
        batch.AddFlowIntent(
            StandardFlowIntents.AwaitUserSubmission,
            context.WorkItem.SourceNodeId,
            "Missing-intent frame produced an interaction spec and must wait for the user.");

        return batch.Build();
    }
}
