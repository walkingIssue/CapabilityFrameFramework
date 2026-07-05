using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Core.Flow;
using CapabilityFrame.Framework.Core.Frames;

namespace CapabilityFrame.Framework.Tests;

public sealed class RegistryTests
{
    [Fact]
    public void FrameRegistry_ResolvesFrameByWorkItemKind()
    {
        var registry = new FrameRegistry();
        var frame = new EchoFrameDefinition();

        registry.Register(frame);

        var resolved = registry.Resolve<EchoFrameDefinition>("EchoWork");
        Assert.Same(frame, resolved);
        Assert.Equal(typeof(EchoContext), resolved.ContextType);
        Assert.Equal(typeof(EchoOutput), resolved.OutputType);
        Assert.Equal("echo-output.v1", resolved.UntypedOutputContract.ContractVersion);
    }

    [Fact]
    public void FlowRegistry_OrdersRulesByPriorityThenId()
    {
        var registry = new FrameFlowRegistry();
        registry.Add(new TestFlowRule("z_rule", 20));
        registry.Add(new TestFlowRule("a_rule", 10));
        registry.Add(new TestFlowRule("b_rule", 10));

        Assert.Equal(
            ["a_rule", "b_rule", "z_rule"],
            registry.OrderedRules.Select(rule => rule.Id).ToArray());
    }
}

public sealed record EchoContext(string Message);

public sealed record EchoOutput(string Message) : IFrameOutput
{
    public static string ContractVersion => "echo-output.v1";
}

public sealed class EchoFrameDefinition : CapabilityFrameDefinition<EchoContext, EchoOutput>
{
    public override string Id => "echo";
    public override string WorkItemKind => "EchoWork";
    public override ActorKind Actor => ActorKind.SmallModel;
    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability("EmitEcho")],
        [],
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskPlanning);
    public override OutputContract<EchoOutput> OutputContract { get; } = new(
        ArtifactKind: "EchoOutput",
        AllowedPrimitiveNames: [],
        RequiresStoredInteractionSpec: false,
        LocksSideEffectPayload: false);
    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: true,
        RequiresUserInteraction: false,
        ClosesFrameOnValidArtifact: true);

    public override EchoContext BuildContext(FrameExecutionContext context)
    {
        return new EchoContext(context.WorkItem.Goal);
    }

    public override PromptSpec BuildPrompt(EchoContext context)
    {
        return new PromptSpec("Return echo JSON.", context.Message);
    }

    public override ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<EchoOutput> artifact)
    {
        return ReducerResult.Empty;
    }
}

public sealed class TestFlowRule : IFrameFlowRule
{
    public TestFlowRule(string id, int priority)
    {
        Id = id;
        Priority = priority;
    }

    public string Id { get; }
    public int Priority { get; }
    public bool Applies(FrameFlowContext context) => true;
    public FrameFlowDecision Evaluate(FrameFlowContext context) => new(
        Id,
        FrameFlowDecisionKind.NoOp,
        "Test rule.",
        []);
}

