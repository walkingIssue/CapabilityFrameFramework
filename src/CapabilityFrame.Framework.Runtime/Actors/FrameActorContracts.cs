using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Runtime.Actors;

public sealed record FrameActorContext(
    FrameworkSession Session,
    CapabilityFrameEnvelope Frame,
    WorkItem WorkItem,
    GraphSnapshot Graph,
    object LocalContext,
    PromptSpec Prompt,
    Type OutputType,
    FrameInvocationPacket InvocationPacket);

public sealed record FrameActorResult(
    object Output,
    string? RawJson = null,
    IReadOnlyDictionary<string, string>? TraceAttributes = null);

public interface IFrameActor
{
    string Id { get; }
    bool CanHandle(FrameActorContext context);

    ValueTask<FrameActorResult> ExecuteAsync(
        FrameActorContext context,
        CancellationToken cancellationToken = default);
}

public interface IFrameActorDescriptorOverride
{
    string ImplementationType { get; }
}
