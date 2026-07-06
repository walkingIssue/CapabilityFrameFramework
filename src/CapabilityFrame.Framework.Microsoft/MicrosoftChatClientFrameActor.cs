using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Builder;
using Microsoft.Extensions.AI;

namespace CapabilityFrame.Framework.Microsoft;

public sealed record MicrosoftChatClientFrameActorOptions(
    IReadOnlyDictionary<ActorKind, string> ModelIds,
    IReadOnlyList<ActorKind> ActorKinds,
    IMicrosoftChatClientAuditSink? AuditSink = null,
    bool IncludeSensitiveAuditData = false)
{
    public static MicrosoftChatClientFrameActorOptions Default { get; } = new(
        new Dictionary<ActorKind, string>(),
        [ActorKind.SmallModel, ActorKind.StrongResearchModel]);

    public string? ResolveModelId(ActorKind actor)
    {
        return ModelIds.TryGetValue(actor, out var modelId)
            ? modelId
            : null;
    }
}

public sealed class MicrosoftChatClientFrameActor : IFrameActor
{
    private readonly Func<FrameActorContext, IChatClient> _chatClientFactory;
    private readonly MicrosoftChatClientFrameActorOptions _options;
    private readonly JsonSerializerOptions _jsonOptions;

    public MicrosoftChatClientFrameActor(IChatClient chatClient)
        : this(_ => chatClient)
    {
    }

    public MicrosoftChatClientFrameActor(Func<FrameActorContext, IChatClient> chatClientFactory)
        : this(
            chatClientFactory,
            MicrosoftChatClientFrameActorOptions.Default,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
    {
    }

    public MicrosoftChatClientFrameActor(
        Func<FrameActorContext, IChatClient> chatClientFactory,
        MicrosoftChatClientFrameActorOptions options,
        JsonSerializerOptions jsonOptions)
    {
        _chatClientFactory = chatClientFactory ?? throw new ArgumentNullException(nameof(chatClientFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _jsonOptions = jsonOptions ?? throw new ArgumentNullException(nameof(jsonOptions));
    }

    public string Id => "microsoft_chat_client_actor";

    public bool CanHandle(FrameActorContext context)
    {
        return _options.ActorKinds.Contains(context.Frame.ActiveActor);
    }

    public async ValueTask<FrameActorResult> ExecuteAsync(
        FrameActorContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var chatClient = _chatClientFactory(context);
        var messages = new ChatMessage[]
        {
            new(ChatRole.System, BuildSystemMessage(context)),
            new(ChatRole.User, BuildUserMessage(context))
        };
        var options = new ChatOptions
        {
            ModelId = _options.ResolveModelId(context.Frame.ActiveActor),
            ResponseFormat = ChatResponseFormat.Json
        };
        var response = await chatClient.GetResponseAsync(
            messages,
            options,
            cancellationToken);
        if (MicrosoftChatClientAudit.ShouldCapture(context.Session.AuditMode) &&
            _options.AuditSink is not null)
        {
            await _options.AuditSink.RecordAsync(
                MicrosoftChatClientAudit.CreateRecord(
                    context,
                    messages,
                    options,
                    response,
                    _options.IncludeSensitiveAuditData),
                cancellationToken);
        }

        var rawJson = JsonResponseExtractor.Extract(response.Text);
        var output = JsonSerializer.Deserialize(rawJson, context.OutputType, _jsonOptions)
            ?? throw new InvalidOperationException(
                $"Microsoft chat client returned null output for '{context.OutputType.Name}'.");

        var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["provider"] = "microsoft.extensions.ai",
            ["actorAdapter"] = Id,
            ["auditMode"] = context.Session.AuditMode.ToString(),
            ["agentExecutionTraceRequested"] = MicrosoftChatClientAudit.ShouldCapture(context.Session.AuditMode).ToString()
        };
        if (MicrosoftChatClientAudit.ShouldCapture(context.Session.AuditMode))
        {
            attributes["agentExecutionTraceCaptured"] = (_options.AuditSink is not null).ToString();
        }

        if (!string.IsNullOrWhiteSpace(response.ModelId))
        {
            attributes["model"] = response.ModelId;
        }

        if (response.Usage?.InputTokenCount is { } inputTokens)
        {
            attributes["inputTokens"] = inputTokens.ToString();
        }

        if (response.Usage?.OutputTokenCount is { } outputTokens)
        {
            attributes["outputTokens"] = outputTokens.ToString();
        }

        return new FrameActorResult(output, rawJson, attributes);
    }

    private string BuildSystemMessage(FrameActorContext context)
    {
        var packet = context.InvocationPacket;
        var contractJson = JsonSerializer.Serialize(packet.OutputContract, _jsonOptions);
        var manifestJson = JsonSerializer.Serialize(packet.Manifest, _jsonOptions);
        return string.Join(
            "\n\n",
            context.Prompt.SystemInstructions,
            "You are executing exactly one capability frame. Return only one valid JSON value matching the output contract. Do not mutate state, invent UI HTML, or rely on prior chat history.",
            $"Frame definition: {packet.FrameDefinitionId}",
            $"Work item kind: {packet.WorkItemKind}",
            $"Output contract JSON: {contractJson}",
            $"Capability manifest JSON: {manifestJson}");
    }

    private string BuildUserMessage(FrameActorContext context)
    {
        var packetJson = JsonSerializer.Serialize(context.InvocationPacket, _jsonOptions);
        return string.Join(
            "\n\n",
            context.Prompt.UserPrompt,
            "Frame invocation packet JSON:",
            packetJson);
    }
}

internal static class JsonResponseExtractor
{
    public static string Extract(string value)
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

        throw new InvalidOperationException("Microsoft chat client response did not contain valid JSON.");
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

public static class MicrosoftChatClientFrameActorBuilderExtensions
{
    public static ICapabilityFrameBuilder AddMicrosoftChatClientActor(
        this ICapabilityFrameBuilder builder,
        IChatClient chatClient)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(chatClient);
        return builder.AddActor(new MicrosoftChatClientFrameActor(chatClient));
    }

    public static ICapabilityFrameBuilder AddMicrosoftChatClientActor(
        this ICapabilityFrameBuilder builder,
        IChatClient chatClient,
        MicrosoftChatClientFrameActorOptions options)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(chatClient);
        ArgumentNullException.ThrowIfNull(options);
        return builder.AddActor(new MicrosoftChatClientFrameActor(
            _ => chatClient,
            options,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    public static ICapabilityFrameBuilder AddMicrosoftChatClientActor(
        this ICapabilityFrameBuilder builder,
        Func<FrameActorContext, IChatClient> chatClientFactory,
        MicrosoftChatClientFrameActorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(chatClientFactory);
        return builder.AddActor(new MicrosoftChatClientFrameActor(
            chatClientFactory,
            options ?? MicrosoftChatClientFrameActorOptions.Default,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
