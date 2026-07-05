using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Providers;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace CapabilityFrame.Framework.Tests;

public sealed class InferenceProviderFrameActorTests
{
    [Fact]
    public async Task Runtime_CanExecuteFrameThroughInferenceProviderActor()
    {
        var inferenceProvider = new StubInferenceProvider(new InferenceProviderResponse(
            RawText: """
            ```json
            {"message":"hello from model"}
            ```
            """,
            RawJson: null,
            ProviderName: "stub-provider",
            ModelId: "stub-small",
            InputTokens: 12,
            OutputTokens: 5));
        var services = new ServiceCollection();
        services.AddSingleton<IInferenceProvider>(inferenceProvider);
        services.AddSingleton(new InferenceProviderFrameActorOptions(
            new Dictionary<ActorKind, string>
            {
                [ActorKind.SmallModel] = "stub-small"
            }));
        using var provider = services.BuildServiceProvider();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddInferenceProviderActor()
            .Build(provider);

        await runtime.StartSessionAsync(new StartSessionRequest(
            "inference_actor_session",
            "Echo this.",
            [],
            [],
            [OpenWorkItem("work_echo", "inference_actor_session", "EchoWork")]));

        var result = await runtime.RunUntilBlockedAsync("inference_actor_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        var artifact = Assert.Single(result.Snapshot.Artifacts);
        Assert.Equal(ArtifactValidationStatus.Accepted, artifact.ValidationStatus);
        Assert.Equal("""{"message":"hello from model"}""", artifact.RawJson);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("provider", out var providerName) && providerName == "stub-provider");
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("model", out var model) && model == "stub-small");
        var request = Assert.Single(inferenceProvider.Requests);
        Assert.Equal("EchoOutput", request.OutputContract.ArtifactKind);
        Assert.Equal("stub-small", request.ModelId);
    }

    [Fact]
    public async Task Runtime_RejectsInteractionOutputWithDisallowedPrimitive()
    {
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new AskUserFrameDefinition())
            .AddActor(new ScriptedFrameActor()
                .Add(
                    "AskUser",
                    new InteractionSpecOutput(
                        "capture_answer",
                        [
                            new InteractionComponentOutput(
                                "bad_component",
                                "UnsupportedPrimitive",
                                """{"label":"This should not be accepted."}""")
                        ])))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "invalid_interaction_session",
            "Ask a question.",
            [],
            [],
            [OpenWorkItem("work_ask", "invalid_interaction_session", "AskUser")]));

        var result = await runtime.RunUntilBlockedAsync("invalid_interaction_session");

        Assert.Equal(RuntimeRunStatus.ArtifactRejected, result.Status);
        Assert.Empty(result.Snapshot.InteractionSpecs);
        Assert.Equal(WorkItemStatus.Blocked, Assert.Single(result.Snapshot.WorkItems).Status);
        var artifact = Assert.Single(result.Snapshot.Artifacts);
        Assert.Equal(ArtifactValidationStatus.Rejected, artifact.ValidationStatus);
        Assert.Contains(artifact.ValidationErrors, error => error.Contains("interaction_primitive_not_allowed", StringComparison.Ordinal));
        Assert.Contains(result.Snapshot.Trace, trace => trace.Action == TraceAction.Rejected);
    }

    private static WorkItem OpenWorkItem(string id, string sessionId, string kind)
    {
        return new WorkItem(
            id,
            sessionId,
            kind,
            WorkItemStatus.Open,
            "Run the test work item.",
            1,
            [],
            null,
            null,
            DateTimeOffset.UtcNow,
            null,
            null);
    }
}

public sealed class StubInferenceProvider : IInferenceProvider
{
    private readonly InferenceProviderResponse _response;

    public StubInferenceProvider(InferenceProviderResponse response)
    {
        _response = response;
    }

    public List<InferenceProviderRequest> Requests { get; } = [];

    public Task<InferenceProviderResponse> CompleteAsync(
        InferenceProviderRequest request,
        CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_response);
    }
}
