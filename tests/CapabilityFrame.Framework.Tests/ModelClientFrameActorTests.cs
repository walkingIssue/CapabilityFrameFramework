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

public sealed class ModelClientFrameActorTests
{
    [Fact]
    public async Task Runtime_CanExecuteFrameThroughModelClientActor()
    {
        var modelClient = new StubModelClient(new ModelClientResponse(
            RawText: """
            ```json
            {"message":"hello from model"}
            ```
            """,
            RawJson: null,
            ProviderName: "stub-provider",
            ModelName: "stub-small",
            InputTokens: 12,
            OutputTokens: 5));
        var services = new ServiceCollection();
        services.AddSingleton<IModelClient>(modelClient);
        using var provider = services.BuildServiceProvider();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddModelClientActor()
            .Build(provider);

        await runtime.StartSessionAsync(new StartSessionRequest(
            "model_actor_session",
            "Echo this.",
            [],
            [],
            [OpenWorkItem("work_echo", "model_actor_session", "EchoWork")]));

        var result = await runtime.RunUntilBlockedAsync("model_actor_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        var artifact = Assert.Single(result.Snapshot.Artifacts);
        Assert.Equal(ArtifactValidationStatus.Accepted, artifact.ValidationStatus);
        Assert.Equal("""{"message":"hello from model"}""", artifact.RawJson);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("provider", out var provider) && provider == "stub-provider");
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("model", out var model) && model == "stub-small");
        var request = Assert.Single(modelClient.Requests);
        Assert.Equal("EchoOutput", request.OutputContract.ArtifactKind);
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

public sealed class StubModelClient : IModelClient
{
    private readonly ModelClientResponse _response;

    public StubModelClient(ModelClientResponse response)
    {
        _response = response;
    }

    public List<ModelClientRequest> Requests { get; } = [];

    public Task<ModelClientResponse> CompleteAsync(
        ModelClientRequest request,
        CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_response);
    }
}
