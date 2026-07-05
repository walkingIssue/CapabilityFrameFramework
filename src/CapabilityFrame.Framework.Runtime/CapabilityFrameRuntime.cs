using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Core.Flow;
using CapabilityFrame.Framework.Core.Frames;
using CapabilityFrame.Framework.Runtime.Builder;

namespace CapabilityFrame.Framework.Runtime;

public interface ICapabilityFrameRuntime
{
    RuntimeDescriptor Descriptor { get; }
    IFrameRegistry Frames { get; }
    IFrameFlowRegistry Flow { get; }
    IReadOnlyList<ITraceHook> TraceHooks { get; }
    IReadOnlyList<IRuntimeHook> RuntimeHooks { get; }
    IReadOnlyList<IReadModelMaterializer> ReadModelMaterializers { get; }
}

public sealed class CapabilityFrameRuntime : ICapabilityFrameRuntime
{
    private CapabilityFrameRuntime(
        IFrameRegistry frames,
        IFrameFlowRegistry flow,
        IReadOnlyList<ITraceHook> traceHooks,
        IReadOnlyList<IRuntimeHook> runtimeHooks,
        IReadOnlyList<IReadModelMaterializer> readModelMaterializers,
        RuntimeDescriptor descriptor)
    {
        Frames = frames;
        Flow = flow;
        TraceHooks = traceHooks;
        RuntimeHooks = runtimeHooks;
        ReadModelMaterializers = readModelMaterializers;
        Descriptor = descriptor;
    }

    public RuntimeDescriptor Descriptor { get; }
    public IFrameRegistry Frames { get; }
    public IFrameFlowRegistry Flow { get; }
    public IReadOnlyList<ITraceHook> TraceHooks { get; }
    public IReadOnlyList<IRuntimeHook> RuntimeHooks { get; }
    public IReadOnlyList<IReadModelMaterializer> ReadModelMaterializers { get; }

    public static ICapabilityFrameBuilder CreateBuilder() => new CapabilityFrameBuilder();

    internal static CapabilityFrameRuntime FromRegistrations(
        IReadOnlyList<ICapabilityFrameDefinition> frames,
        IReadOnlyList<IFrameFlowRule> flowRules,
        IReadOnlyList<ITraceHook> traceHooks,
        IReadOnlyList<IRuntimeHook> runtimeHooks,
        IReadOnlyList<IReadModelMaterializer> readModelMaterializers,
        RuntimeStoreMode storeMode)
    {
        var frameRegistry = new FrameRegistry();
        foreach (var frame in frames)
        {
            frameRegistry.Register(frame);
        }

        var flowRegistry = new FrameFlowRegistry();
        foreach (var rule in flowRules)
        {
            flowRegistry.Add(rule);
        }

        var descriptor = new RuntimeDescriptor(
            storeMode,
            frames
                .Select(frame => new FrameRegistrationDescriptor(
                    frame.Id,
                    frame.WorkItemKind,
                    frame.Actor,
                    frame.UntypedOutputContract.ArtifactKind,
                    frame.GetType().FullName ?? frame.GetType().Name))
                .ToArray(),
            flowRegistry.OrderedRules
                .Select(rule => new RuntimeExtensionDescriptor(
                    rule.Id,
                    rule.GetType().FullName ?? rule.GetType().Name))
                .ToArray(),
            traceHooks
                .Select(hook => new RuntimeExtensionDescriptor(
                    hook.Id,
                    hook.GetType().FullName ?? hook.GetType().Name))
                .ToArray(),
            runtimeHooks
                .Select(hook => new RuntimeHookDescriptor(
                    hook.Id,
                    hook.GetType().FullName ?? hook.GetType().Name,
                    hook.Phases))
                .ToArray(),
            readModelMaterializers
                .Select(materializer => new RuntimeExtensionDescriptor(
                    materializer.Id,
                    materializer.GetType().FullName ?? materializer.GetType().Name))
                .ToArray());

        return new CapabilityFrameRuntime(
            frameRegistry,
            flowRegistry,
            traceHooks.ToArray(),
            runtimeHooks.ToArray(),
            readModelMaterializers.ToArray(),
            descriptor);
    }
}

public sealed record RuntimeDescriptor(
    RuntimeStoreMode StoreMode,
    IReadOnlyList<FrameRegistrationDescriptor> Frames,
    IReadOnlyList<RuntimeExtensionDescriptor> FlowRules,
    IReadOnlyList<RuntimeExtensionDescriptor> TraceHooks,
    IReadOnlyList<RuntimeHookDescriptor> RuntimeHooks,
    IReadOnlyList<RuntimeExtensionDescriptor> ReadModelMaterializers);

public sealed record FrameRegistrationDescriptor(
    string FrameId,
    string WorkItemKind,
    ActorKind Actor,
    string ArtifactKind,
    string ImplementationType);

public sealed record RuntimeExtensionDescriptor(
    string Id,
    string ImplementationType);

public sealed record RuntimeHookDescriptor(
    string Id,
    string ImplementationType,
    IReadOnlyList<RuntimeHookPhase> Phases);

public enum RuntimeStoreMode
{
    InMemory
}
