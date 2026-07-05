using CapabilityFrame.Framework.Abstractions.Frames;

namespace CapabilityFrame.Framework.Abstractions.Providers;

public interface IInferenceProvider
{
    Task<InferenceProviderResponse> CompleteAsync(
        InferenceProviderRequest request,
        CancellationToken cancellationToken);
}

public sealed record InferenceProviderRequest(
    string FrameId,
    ActorKind Actor,
    string? ModelId,
    string SystemInstructions,
    string LocalContextJson,
    CapabilityManifest Manifest,
    OutputContract OutputContract,
    string UserPrompt);

public sealed record InferenceProviderResponse(
    string RawText,
    string? RawJson,
    string ProviderName,
    string ModelId,
    int? InputTokens,
    int? OutputTokens);
