using CapabilityFrame.Framework.Abstractions.Frames;

namespace CapabilityFrame.Framework.Abstractions.Providers;

public interface IModelClient
{
    Task<ModelClientResponse> CompleteAsync(
        ModelClientRequest request,
        CancellationToken cancellationToken);
}

public sealed record ModelClientRequest(
    string FrameId,
    ActorKind Actor,
    string SystemInstructions,
    string LocalContextJson,
    CapabilityManifest Manifest,
    OutputContract OutputContract,
    string UserPrompt);

public sealed record ModelClientResponse(
    string RawText,
    string? RawJson,
    string ProviderName,
    string ModelName,
    int? InputTokens,
    int? OutputTokens);

