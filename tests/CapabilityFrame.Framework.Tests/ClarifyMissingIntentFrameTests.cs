using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Serialization;
using CapabilityFrame.Framework.StandardFrames;
using CapabilityFrame.Framework.StandardFrames.ClarifyMissingIntent;
using CapabilityFrame.Framework.StandardFrames.Payloads;

namespace CapabilityFrame.Framework.Tests;

public sealed class ClarifyMissingIntentFrameTests
{
    [Fact]
    public void BuildContext_ReadsSourceQuestionFromTypedGraph()
    {
        var frame = new ClarifyMissingIntentFrame();
        var context = CreateExecutionContext("node_question");

        var missingIntent = frame.BuildContext(context);

        Assert.Equal("node_question", missingIntent.QuestionNodeId);
        Assert.Equal("time_window", missingIntent.QuestionKind);
        Assert.Equal("What time window should this work use?", missingIntent.Prompt);
        Assert.Contains(StandardPrimitiveNames.DateRange, missingIntent.AllowedPrimitiveNames);
        Assert.Contains(StandardPrimitiveNames.FreeformText, missingIntent.AllowedPrimitiveNames);
    }

    [Fact]
    public void BuildPrompt_StaysDomainNeutralAndIncludesLocalQuestion()
    {
        var frame = new ClarifyMissingIntentFrame();
        var prompt = frame.BuildPrompt(new MissingIntentContext(
            "node_question",
            "operating_context",
            "What context should this work use?",
            [
                StandardPrimitiveNames.ExplanationText,
                StandardPrimitiveNames.FreeformText
            ]));

        Assert.Contains("Do not assume a fixed application domain", prompt.UserPrompt);
        Assert.Contains("operating_context", prompt.UserPrompt);
        Assert.Contains("What context should this work use?", prompt.UserPrompt);
        Assert.DoesNotContain("hotel", prompt.UserPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reduce_ProducesInteractionDraftAndAwaitUserFlowIntent()
    {
        var frameDefinition = new ClarifyMissingIntentFrame();
        var context = CreateReductionContext(frameDefinition);
        var output = new InteractionSpecOutput(
            "clarify_missing_intent",
            [
                new InteractionComponentOutput(
                    "explain_missing_intent",
                    StandardPrimitiveNames.ExplanationText,
                    """{"text":"I need this before I can safely continue."}"""),
                new InteractionComponentOutput(
                    "time_window",
                    StandardPrimitiveNames.DateRange,
                    """{"label":"What time window should this work use?"}""")
            ]);
        var artifact = new ValidatedArtifact<InteractionSpecOutput>(
            new ModelArtifact(
                "artifact_1",
                "session_1",
                "frame_1",
                ActorKind.SmallModel,
                StandardArtifactKinds.InteractionSpecProposal,
                "{}",
                "{}",
                ArtifactValidationStatus.Accepted,
                [],
                DateTimeOffset.UtcNow),
            output);

        var result = frameDefinition.Reduce(context, artifact);

        var draft = Assert.Single(result.InteractionSpecs);
        Assert.Equal("clarify_missing_intent", draft.Intent);
        Assert.Equal(2, draft.Components.Count);
        Assert.Contains(draft.Components, component => component.PrimitiveName == StandardPrimitiveNames.DateRange);
        var flowIntent = Assert.Single(result.FlowIntents);
        Assert.Equal(StandardFlowIntents.AwaitUserSubmission, flowIntent.Intent);
        Assert.Equal("node_question", flowIntent.SourceNodeId);
    }

    private static FrameExecutionContext CreateExecutionContext(string sourceNodeId)
    {
        var graph = CreateGraph();
        return new FrameExecutionContext(
            CreateSession(),
            CreateWorkItem(sourceNodeId),
            graph,
            []);
    }

    private static FrameReductionContext CreateReductionContext(ClarifyMissingIntentFrame frameDefinition)
    {
        var session = CreateSession();
        var workItem = CreateWorkItem("node_question");
        var frame = new CapabilityFrameEnvelope(
            "frame_1",
            session.Id,
            session.Revision,
            workItem.Id,
            workItem.Kind,
            frameDefinition.Actor,
            workItem.Goal,
            "{}",
            frameDefinition.Manifest,
            frameDefinition.UntypedOutputContract,
            frameDefinition.TransitionPolicy,
            FrameStatus.Validated,
            DateTimeOffset.UtcNow,
            null);

        return new FrameReductionContext(
            session,
            frame,
            workItem,
            CreateGraph());
    }

    private static FrameworkSession CreateSession()
    {
        return new FrameworkSession(
            "session_1",
            3,
            "Active",
            "Do a piece of work.",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
    }

    private static WorkItem CreateWorkItem(string sourceNodeId)
    {
        return new WorkItem(
            "work_1",
            "session_1",
            StandardWorkItemKinds.ClarifyMissingIntent,
            WorkItemStatus.Open,
            "Ask for missing work context.",
            3,
            [sourceNodeId],
            sourceNodeId,
            null,
            DateTimeOffset.UtcNow,
            null,
            null);
    }

    private static GraphSnapshot CreateGraph()
    {
        var json = new GraphPayloadJson();
        var question = new GraphNode(
            "node_question",
            "session_1",
            OpenQuestionPayload.Kind,
            OpenQuestionPayload.SchemaVersion,
            json.Serialize(new OpenQuestionPayload(
                "time_window",
                "What time window should this work use?")),
            NodeAuthority.HarnessDerived,
            NodeStatus.NeedsConfirmation,
            [],
            [],
            [],
            DateTimeOffset.UtcNow,
            null);

        return new GraphSnapshot(
            "session_1",
            3,
            [question],
            []);
    }
}
