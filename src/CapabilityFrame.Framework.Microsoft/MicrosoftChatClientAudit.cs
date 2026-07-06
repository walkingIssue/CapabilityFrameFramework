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
