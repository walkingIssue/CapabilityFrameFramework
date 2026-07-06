using System.Diagnostics;
using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Runtime.Actors;
using Microsoft.Extensions.AI;

namespace CapabilityFrame.Framework.Microsoft;

public sealed record MicrosoftChatClientAuditRecord(
    string SessionId,
    string FrameId,
    string FrameDefinitionId,
    string WorkItemId,
    string WorkItemKind,
    WorkflowAuditMode AuditMode,
    string RequestJson,
    string ResponseJson,
    bool SensitiveDataIncluded,
    DateTimeOffset CreatedAt);

public interface IMicrosoftChatClientAuditSink
{
    ValueTask RecordAsync(
        MicrosoftChatClientAuditRecord record,
        CancellationToken cancellationToken = default);
}

public sealed class InMemoryMicrosoftChatClientAuditSink : IMicrosoftChatClientAuditSink
{
    private readonly List<MicrosoftChatClientAuditRecord> _records = [];

    public IReadOnlyList<MicrosoftChatClientAuditRecord> Records => _records;

    public ValueTask RecordAsync(
        MicrosoftChatClientAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _records.Add(record);
        return ValueTask.CompletedTask;
    }
}

public sealed class CompositeMicrosoftChatClientAuditSink : IMicrosoftChatClientAuditSink
{
    private readonly IReadOnlyList<IMicrosoftChatClientAuditSink> _sinks;

    public CompositeMicrosoftChatClientAuditSink(params IMicrosoftChatClientAuditSink[] sinks)
        : this((IReadOnlyList<IMicrosoftChatClientAuditSink>)sinks)
    {
    }

    public CompositeMicrosoftChatClientAuditSink(IReadOnlyList<IMicrosoftChatClientAuditSink> sinks)
    {
        ArgumentNullException.ThrowIfNull(sinks);
        _sinks = sinks.Where(sink => sink is not null).ToArray();
    }

    public async ValueTask RecordAsync(
        MicrosoftChatClientAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var sink in _sinks)
        {
            await sink.RecordAsync(record, cancellationToken);
        }
    }
}

public sealed record MicrosoftChatClientActivityAuditSinkOptions(
    string ActivityName = "capability_frame.microsoft.chat",
    bool IncludeJsonPayloads = false);

public sealed class ActivitySourceMicrosoftChatClientAuditSink : IMicrosoftChatClientAuditSink, IDisposable
{
    public const string DefaultSourceName = "CapabilityFrame.Framework.Microsoft";

    private readonly ActivitySource _activitySource;
    private readonly MicrosoftChatClientActivityAuditSinkOptions _options;
    private readonly bool _ownsActivitySource;

    public ActivitySourceMicrosoftChatClientAuditSink()
        : this(
            new ActivitySource(DefaultSourceName),
            new MicrosoftChatClientActivityAuditSinkOptions(),
            ownsActivitySource: true)
    {
    }

    public ActivitySourceMicrosoftChatClientAuditSink(
        ActivitySource activitySource,
        MicrosoftChatClientActivityAuditSinkOptions? options = null)
        : this(activitySource, options ?? new MicrosoftChatClientActivityAuditSinkOptions(), ownsActivitySource: false)
    {
    }

    private ActivitySourceMicrosoftChatClientAuditSink(
        ActivitySource activitySource,
        MicrosoftChatClientActivityAuditSinkOptions options,
        bool ownsActivitySource)
    {
        _activitySource = activitySource ?? throw new ArgumentNullException(nameof(activitySource));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _ownsActivitySource = ownsActivitySource;
    }

    public ValueTask RecordAsync(
        MicrosoftChatClientAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = _activitySource.StartActivity(_options.ActivityName, ActivityKind.Client);
        if (activity is null)
        {
            return ValueTask.CompletedTask;
        }

        activity.SetTag("gen_ai.system", "microsoft.extensions.ai");
        activity.SetTag("gen_ai.operation.name", "chat");
        activity.SetTag("capability_frame.session.id", record.SessionId);
        activity.SetTag("capability_frame.frame.id", record.FrameId);
        activity.SetTag("capability_frame.frame.definition_id", record.FrameDefinitionId);
        activity.SetTag("capability_frame.work_item.id", record.WorkItemId);
        activity.SetTag("capability_frame.work_item.kind", record.WorkItemKind);
        activity.SetTag("capability_frame.audit.mode", record.AuditMode.ToString());
        activity.SetTag("capability_frame.audit.sensitive_data_included", record.SensitiveDataIncluded);
        activity.SetTag("capability_frame.audit.created_at", record.CreatedAt.ToString("O"));

        activity.AddEvent(new ActivityEvent(
            "microsoft.chat.request",
            tags: BuildPayloadTags("request_json", record.RequestJson)));
        activity.AddEvent(new ActivityEvent(
            "microsoft.chat.response",
            tags: BuildPayloadTags("response_json", record.ResponseJson)));
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        if (_ownsActivitySource)
        {
            _activitySource.Dispose();
        }
    }

    private ActivityTagsCollection BuildPayloadTags(string key, string value)
    {
        var tags = new ActivityTagsCollection
        {
            ["capability_frame.audit.payload_included"] = _options.IncludeJsonPayloads
        };
        if (_options.IncludeJsonPayloads)
        {
            tags[$"capability_frame.audit.{key}"] = value;
        }

        return tags;
    }
}

internal static class MicrosoftChatClientAudit
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static bool ShouldCapture(WorkflowAuditMode auditMode)
    {
        return auditMode is WorkflowAuditMode.AgentExecutionTrace or WorkflowAuditMode.DebugStepThrough;
    }

    public static MicrosoftChatClientAuditRecord CreateRecord(
        FrameActorContext context,
        IReadOnlyList<ChatMessage> messages,
        ChatOptions? options,
        ChatResponse response,
        bool includeSensitiveData)
    {
        var request = new
        {
            messages = messages.Select(message => new
            {
                role = message.Role.ToString(),
                text = includeSensitiveData ? message.Text : null,
                textLength = message.Text?.Length ?? 0
            }),
            options = new
            {
                options?.ModelId,
                responseFormat = options?.ResponseFormat?.ToString()
            }
        };
        var responseDto = new
        {
            response.ModelId,
            text = includeSensitiveData ? response.Text : null,
            textLength = response.Text?.Length ?? 0,
            usage = response.Usage is null
                ? null
                : new
                {
                    response.Usage.InputTokenCount,
                    response.Usage.OutputTokenCount,
                    response.Usage.TotalTokenCount
                }
        };

        return new MicrosoftChatClientAuditRecord(
            context.Session.Id,
            context.Frame.Id,
            context.InvocationPacket.FrameDefinitionId,
            context.WorkItem.Id,
            context.WorkItem.Kind,
            context.Session.AuditMode,
            JsonSerializer.Serialize(request, JsonOptions),
            JsonSerializer.Serialize(responseDto, JsonOptions),
            includeSensitiveData,
            DateTimeOffset.UtcNow);
    }
}
