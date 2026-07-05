using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Providers;

namespace CapabilityFrame.Framework.Runtime.Actors;

public sealed record InferenceProviderFrameActorOptions(
    IReadOnlyDictionary<ActorKind, string> ModelIds)
{
    public static InferenceProviderFrameActorOptions Empty { get; } = new(
        new Dictionary<ActorKind, string>());

    public string? ResolveModelId(ActorKind actor)
    {
        return ModelIds.TryGetValue(actor, out var modelId)
            ? modelId
            : null;
    }
}

public sealed class InferenceProviderFrameActor : IFrameActor
{
    private readonly IInferenceProvider _inferenceProvider;
    private readonly InferenceProviderFrameActorOptions _options;
    private readonly JsonSerializerOptions _jsonOptions;

    public InferenceProviderFrameActor(IInferenceProvider inferenceProvider)
        : this(
            inferenceProvider,
            InferenceProviderFrameActorOptions.Empty,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
    {
    }

    public InferenceProviderFrameActor(
        IInferenceProvider inferenceProvider,
        InferenceProviderFrameActorOptions options)
        : this(
            inferenceProvider,
            options,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
    {
    }

    public InferenceProviderFrameActor(
        IInferenceProvider inferenceProvider,
        InferenceProviderFrameActorOptions options,
        JsonSerializerOptions jsonOptions)
    {
        _inferenceProvider = inferenceProvider ?? throw new ArgumentNullException(nameof(inferenceProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _jsonOptions = jsonOptions ?? throw new ArgumentNullException(nameof(jsonOptions));
    }

    public string Id => "inference_provider_actor";

    public bool CanHandle(FrameActorContext context)
    {
        return context.Frame.ActiveActor is ActorKind.SmallModel or ActorKind.StrongResearchModel;
    }

    public async ValueTask<FrameActorResult> ExecuteAsync(
        FrameActorContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var localContextJson = JsonSerializer.Serialize(
            context.LocalContext,
            context.LocalContext.GetType(),
            _jsonOptions);
        var response = await _inferenceProvider.CompleteAsync(new InferenceProviderRequest(
            context.Frame.Id,
            context.Frame.ActiveActor,
            _options.ResolveModelId(context.Frame.ActiveActor),
            context.Prompt.SystemInstructions,
            localContextJson,
            context.Frame.Manifest,
            context.Frame.OutputContract,
            context.Prompt.UserPrompt), cancellationToken);
        var rawJson = InferenceJsonExtractor.Extract(response.RawJson, response.RawText);
        var output = JsonSerializer.Deserialize(rawJson, context.OutputType, _jsonOptions)
            ?? throw new InvalidOperationException(
                $"Inference provider '{response.ProviderName}' returned null output for '{context.OutputType.Name}'.");

        var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["provider"] = response.ProviderName,
            ["model"] = response.ModelId
        };
        if (response.InputTokens is not null)
        {
            attributes["inputTokens"] = response.InputTokens.Value.ToString();
        }

        if (response.OutputTokens is not null)
        {
            attributes["outputTokens"] = response.OutputTokens.Value.ToString();
        }

        return new FrameActorResult(output, rawJson, attributes);
    }
}

internal static class InferenceJsonExtractor
{
    public static string Extract(string? rawJson, string rawText)
    {
        if (!string.IsNullOrWhiteSpace(rawJson))
        {
            return EnsureJson(rawJson);
        }

        return EnsureJson(rawText);
    }

    private static string EnsureJson(string value)
    {
        var trimmed = StripMarkdownFence(value.Trim());
        if (TryParse(trimmed))
        {
            return trimmed;
        }

        var objectCandidate = SliceJsonCandidate(trimmed, '{', '}');
        if (objectCandidate is not null && TryParse(objectCandidate))
        {
            return objectCandidate;
        }

        var arrayCandidate = SliceJsonCandidate(trimmed, '[', ']');
        if (arrayCandidate is not null && TryParse(arrayCandidate))
        {
            return arrayCandidate;
        }

        throw new InvalidOperationException("Inference provider response did not contain valid JSON.");
    }

    private static string StripMarkdownFence(string value)
    {
        if (!value.StartsWith("```", StringComparison.Ordinal))
        {
            return value;
        }

        var firstLineBreak = value.IndexOf('\n');
        if (firstLineBreak < 0)
        {
            return value;
        }

        var withoutOpeningFence = value[(firstLineBreak + 1)..].Trim();
        return withoutOpeningFence.EndsWith("```", StringComparison.Ordinal)
            ? withoutOpeningFence[..^3].Trim()
            : withoutOpeningFence;
    }

    private static string? SliceJsonCandidate(string value, char open, char close)
    {
        var start = value.IndexOf(open);
        var end = value.LastIndexOf(close);
        return start >= 0 && end > start
            ? value[start..(end + 1)]
            : null;
    }

    private static bool TryParse(string value)
    {
        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
