using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.DependencyInjection;
using CapabilityFrame.Framework.Runtime.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace CapabilityFrame.Framework.Tests;

public sealed class RuntimeBuilderTests
{
    [Fact]
    public void Build_FreezesRegisteredFramesFlowHooksAndMaterializers()
    {
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddFlowRule(new SmokeFlowRule())
            .AddTraceHook(new SmokeTraceHook())
            .AddRuntimeHook(new SmokeRuntimeHook())
            .AddReadModelMaterializer(new SmokeReadModelMaterializer())
            .AddActor(new ScriptedFrameActor())
            .Build();

        Assert.Equal(RuntimeStoreMode.InMemory, runtime.Descriptor.StoreMode);
        Assert.Equal("EchoWork", Assert.Single(runtime.Descriptor.Frames).WorkItemKind);
        Assert.Equal("smoke_flow", Assert.Single(runtime.Descriptor.FlowRules).Id);
        Assert.Equal("smoke_trace", Assert.Single(runtime.Descriptor.TraceHooks).Id);
        Assert.Equal("smoke_runtime", Assert.Single(runtime.Descriptor.RuntimeHooks).Id);
        Assert.Equal("smoke_work_view", Assert.Single(runtime.Descriptor.ReadModelMaterializers).Id);
        Assert.Equal("scripted_actor", Assert.Single(runtime.Descriptor.Actors).Id);
        Assert.Equal("interaction_spec_output", Assert.Single(runtime.Descriptor.OutputValidators).Id);
        Assert.IsType<EchoFrameDefinition>(runtime.Frames.Resolve("EchoWork"));
    }

    [Fact]
    public void AddCapabilityFrameRuntime_ResolvesRuntimeFromServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddCapabilityFrameRuntime(framework =>
        {
            framework
                .UseInMemoryStores()
                .AddFrame<EchoFrameDefinition>()
                .AddFlowRule<SmokeFlowRule>()
                .AddTraceHook<SmokeTraceHook>()
                .AddRuntimeHook<SmokeRuntimeHook>()
                .AddReadModelMaterializer<SmokeReadModelMaterializer>()
                .AddActor<ScriptedFrameActor>();
        });

        using var provider = services.BuildServiceProvider();
        var runtime = provider.GetRequiredService<ICapabilityFrameRuntime>();

        Assert.Equal("EchoWork", Assert.Single(runtime.Descriptor.Frames).WorkItemKind);
        Assert.Equal("smoke_work_view", Assert.Single(runtime.ReadModelMaterializers).Id);
        Assert.Equal("scripted_actor", Assert.Single(runtime.Actors).Id);
        Assert.Equal("interaction_spec_output", Assert.Single(runtime.OutputValidators).Id);
    }

    [Fact]
    public async Task DecorateActors_WrapsActorsBeforeExecution()
    {
        var observedFrames = new List<string>();
        var actor = new ScriptedFrameActor()
            .Add("EchoWork", new EchoOutput("hello decorated actor"));
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddActor(actor)
            .DecorateActors(inner => new ObservingFrameActor(inner, context =>
            {
                observedFrames.Add(context.InvocationPacket.FrameDefinitionId);
            }))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "session_decorated_actor",
            "Echo this.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo_decorated",
                    "session_decorated_actor",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var result = await runtime.RunUntilBlockedAsync("session_decorated_actor");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        Assert.Equal(["echo"], observedFrames);
    }

    [Fact]
    public void Build_RejectsDuplicateExtensionIds()
    {
        var builder = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddTraceHook(new SmokeTraceHook())
            .AddTraceHook(new SmokeTraceHook());

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains("Duplicate trace hook id 'smoke_trace'", error.Message);
    }

    [Fact]
    public void Build_RequiresStoreConfiguration()
    {
        var builder = CapabilityFrameRuntime
            .CreateBuilder()
            .AddFrame(new EchoFrameDefinition());

        var error = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains("stores are not configured", error.Message);
    }

    [Fact]
    public async Task Runtime_ExecutesQueuedWorkWithScriptedActor()
    {
        var actor = new ScriptedFrameActor()
            .Add(
                "EchoWork",
                new EchoOutput("hello runtime"),
                new Dictionary<string, string>
                {
                    ["agentRole"] = "echo_agent"
                });
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddFlowRule(new SmokeFlowRule())
            .AddTraceHook(new SmokeTraceHook())
            .AddRuntimeHook(new SmokeRuntimeHook())
            .AddReadModelMaterializer(new SmokeReadModelMaterializer())
            .AddActor(actor)
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "session_runtime",
            "Echo this.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo",
                    "session_runtime",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var result = await runtime.RunUntilBlockedAsync("session_runtime");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        Assert.Equal(1, result.TurnsExecuted);
        Assert.Single(result.Snapshot.Artifacts);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("agentRole", out var role) && role == "echo_agent");
        Assert.Contains(result.Snapshot.Trace, trace => trace.Action == TraceAction.Routed);
        Assert.Equal(WorkItemStatus.Closed, Assert.Single(result.Snapshot.WorkItems).Status);
        Assert.NotEmpty(result.Snapshot.ReadModelPatches);
    }
}

public sealed class SmokeFlowRule : IFrameFlowRule
{
    public string Id => "smoke_flow";
    public int Priority => 10;
    public bool Applies(FrameFlowContext context) => true;
    public FrameFlowDecision Evaluate(FrameFlowContext context) => new(
        Id,
        FrameFlowDecisionKind.NoOp,
        "Smoke flow rule.",
        []);
}

public sealed class SmokeTraceHook : ITraceHook
{
    public string Id => "smoke_trace";

    public ValueTask OnTraceAsync(
        TraceHookContext context,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.CompletedTask;
    }
}

public sealed class SmokeRuntimeHook : IRuntimeHook
{
    public string Id => "smoke_runtime";
    public IReadOnlyList<RuntimeHookPhase> Phases { get; } =
    [
        RuntimeHookPhase.BeforeFrameDispatch,
        RuntimeHookPhase.AfterTraceCommitted
    ];

    public ValueTask<RuntimeHookResult> HandleAsync(
        RuntimeHookContext context,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(RuntimeHookResult.Empty);
    }
}

public sealed class SmokeReadModelMaterializer : IReadModelMaterializer
{
    public string Id => "smoke_work_view";

    public ValueTask<IReadOnlyList<ReadModelPatch>> MaterializeAsync(
        ReadModelMaterializationContext context,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult<IReadOnlyList<ReadModelPatch>>(
        [
            new ReadModelPatch(
                new ReadModelKey("smoke_work_view", context.Session.Id),
                "replace",
                """{"status":"materialized"}""",
                context.Trace.Select(trace => trace.Subject).ToArray())
        ]);
    }
}

public sealed class ObservingFrameActor : IFrameActor
{
    private readonly IFrameActor _inner;
    private readonly Action<FrameActorContext> _onExecute;

    public ObservingFrameActor(IFrameActor inner, Action<FrameActorContext> onExecute)
    {
        _inner = inner;
        _onExecute = onExecute;
    }

    public string Id => _inner.Id;

    public bool CanHandle(FrameActorContext context) => _inner.CanHandle(context);

    public ValueTask<FrameActorResult> ExecuteAsync(
        FrameActorContext context,
        CancellationToken cancellationToken = default)
    {
        _onExecute(context);
        return _inner.ExecuteAsync(context, cancellationToken);
    }
}
