using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Graph;
using CapabilityFrame.Framework.Core.Reducers;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Execution;
using CapabilityFrame.Framework.Runtime.Interactions;

namespace CapabilityFrame.Framework.Tests;

public sealed class InteractionRuntimeTests
{
    [Fact]
    public async Task Runtime_StopsForInteractionAndResumesFromSubmission()
    {
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new AskUserFrameDefinition())
            .AddInteractionSubmissionReducer(new CaptureAnswerSubmissionReducer())
            .AddActor(new ScriptedFrameActor()
                .Add(
                    "AskUser",
                    new InteractionSpecOutput(
                        "capture_answer",
                        [
                            new InteractionComponentOutput(
                                "answer_text",
                                "FreeformText",
                                """{"label":"What should the answer be?"}""")
                        ])))
            .Build();
        var session = await runtime.StartSessionAsync(new StartSessionRequest(
            "interaction_session",
            "Ask a question.",
            [],
            [],
            [
                new WorkItem(
                    "work_ask",
                    "interaction_session",
                    "AskUser",
                    WorkItemStatus.Open,
                    "Ask the user for an answer.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var waiting = await runtime.RunUntilBlockedAsync(session.Id);

        Assert.Equal(RuntimeRunStatus.WaitingForUser, waiting.Status);
        var spec = Assert.Single(waiting.Snapshot.InteractionSpecs);
        Assert.Equal(InteractionSpecStatus.Open, spec.Status);
        Assert.Equal(WorkItemStatus.WaitingForUser, Assert.Single(waiting.Snapshot.WorkItems).Status);

        var submitted = await runtime.SubmitInteractionAsync(new SubmitInteractionRequest(
            session.Id,
            spec.Id,
            """{"text":"blue"}""",
            waiting.Snapshot.Session.Revision));

        Assert.Equal(RuntimeRunStatus.NoOpenWork, submitted.Status);
        Assert.Equal(UserSubmissionStatus.Accepted, Assert.Single(submitted.Snapshot.UserSubmissions).Status);
        Assert.Equal(InteractionSpecStatus.Submitted, Assert.Single(submitted.Snapshot.InteractionSpecs).Status);
        Assert.Equal(WorkItemStatus.Closed, Assert.Single(submitted.Snapshot.WorkItems).Status);
        var answer = submitted.Snapshot.Graph.ReadTyped().Of<TestSubmittedAnswerPayload>().Latest();
        Assert.Equal("""{"text":"blue"}""", answer.Payload.PayloadJson);
        Assert.Contains(submitted.Snapshot.Trace, trace => trace.Action == TraceAction.Submitted);
    }
}

public sealed class AskUserFrameDefinition : CapabilityFrameDefinition<EchoContext, InteractionSpecOutput>
{
    public override string Id => "ask_user";
    public override string WorkItemKind => "AskUser";
    public override ActorKind Actor => ActorKind.SmallModel;
    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability("EmitInteractionSpec")],
        [new InteractionPrimitiveCapability("FreeformText")],
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskWork);
    public override OutputContract<InteractionSpecOutput> OutputContract { get; } = new(
        "InteractionSpecProposal",
        ["FreeformText"],
        RequiresStoredInteractionSpec: true,
        LocksSideEffectPayload: false);
    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: true,
        RequiresUserInteraction: true,
        ClosesFrameOnValidArtifact: false);

    public override EchoContext BuildContext(FrameExecutionContext context)
    {
        return new EchoContext(context.WorkItem.Goal);
    }

    public override PromptSpec BuildPrompt(EchoContext context)
    {
        return new PromptSpec("Ask the user.", context.Message);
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
        return batch.Build();
    }
}

public sealed class CaptureAnswerSubmissionReducer : IInteractionSubmissionReducer
{
    public string Id => "capture_answer";
    public bool CanReduce(InteractionSubmissionContext context)
    {
        return context.InteractionSpec.Intent == "capture_answer";
    }

    public ValueTask<ReducerResult> ReduceAsync(
        InteractionSubmissionContext context,
        CancellationToken cancellationToken = default)
    {
        var batch = new ReducerBatchBuilder(context.Session.Id, context.Session.Revision);
        batch.AddNode(
            new TestSubmittedAnswerPayload(context.Submission.PayloadJson),
            NodeAuthority.UserConfirmed,
            NodeStatus.Accepted,
            sourceSubmissionIds: [context.Submission.Id]);
        batch.AddEvent(
            "AnswerCaptured",
            context.Submission.PayloadJson,
            sourceInteractionSpecId: context.InteractionSpec.Id,
            sourceSubmissionId: context.Submission.Id);
        return ValueTask.FromResult(batch.Build());
    }
}

public sealed record TestSubmittedAnswerPayload(string PayloadJson) : IGraphPayload
{
    public static string Kind => "test.submitted_answer";
    public static string SchemaVersion => "v1";
}
