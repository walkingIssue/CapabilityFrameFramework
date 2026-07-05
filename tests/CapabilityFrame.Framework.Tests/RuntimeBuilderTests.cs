using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.DependencyInjection;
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
            .Build();

        Assert.Equal(RuntimeStoreMode.InMemory, runtime.Descriptor.StoreMode);
        Assert.Equal("EchoWork", Assert.Single(runtime.Descriptor.Frames).WorkItemKind);
        Assert.Equal("smoke_flow", Assert.Single(runtime.Descriptor.FlowRules).Id);
        Assert.Equal("smoke_trace", Assert.Single(runtime.Descriptor.TraceHooks).Id);
        Assert.Equal("smoke_runtime", Assert.Single(runtime.Descriptor.RuntimeHooks).Id);
        Assert.Equal("smoke_work_view", Assert.Single(runtime.Descriptor.ReadModelMaterializers).Id);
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
                .AddReadModelMaterializer<SmokeReadModelMaterializer>();
        });

        using var provider = services.BuildServiceProvider();
        var runtime = provider.GetRequiredService<ICapabilityFrameRuntime>();

        Assert.Equal("EchoWork", Assert.Single(runtime.Descriptor.Frames).WorkItemKind);
        Assert.Equal("smoke_work_view", Assert.Single(runtime.ReadModelMaterializers).Id);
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
        return ValueTask.FromResult<IReadOnlyList<ReadModelPatch>>([]);
    }
}
