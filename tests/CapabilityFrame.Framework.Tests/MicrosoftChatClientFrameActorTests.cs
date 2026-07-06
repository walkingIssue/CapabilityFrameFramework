using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Microsoft;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Execution;
using Microsoft.Extensions.AI;

namespace CapabilityFrame.Framework.Tests;

public sealed class MicrosoftChatClientFrameActorTests
{
    [Fact]
    public async Task Runtime_CanExecuteFrameThroughMicrosoftChatClientActor()
    {
        var chatClient = new StubChatClient("""{"message":"from microsoft substrate"}""");
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddMicrosoftChatClientActor(
                chatClient,
                new MicrosoftChatClientFrameActorOptions(
                    new Dictionary<ActorKind, string>
                    {
                        [ActorKind.SmallModel] = "stub-model"
                    },
                    [ActorKind.SmallModel]))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "microsoft_actor_session",
            "Echo through Microsoft.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo",
                    "microsoft_actor_session",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var result = await runtime.RunUntilBlockedAsync("microsoft_actor_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        Assert.Equal(ArtifactValidationStatus.Accepted, Assert.Single(result.Snapshot.Artifacts).ValidationStatus);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("actorAdapter", out var adapter) && adapter == "microsoft_chat_client_actor");
        Assert.Equal("stub-model", chatClient.Options?.ModelId);
        Assert.Contains(chatClient.Messages, message => message.Text.Contains("Frame invocation packet JSON", StringComparison.Ordinal));
        Assert.Contains(chatClient.Messages, message => message.Text.Contains("Output contract JSON", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ResultGraphOnlyAuditMode_DoesNotCaptureMicrosoftChatAuditRecord()
    {
        var auditSink = new InMemoryMicrosoftChatClientAuditSink();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddMicrosoftChatClientActor(
                new StubChatClient("""{"message":"no audit capture"}"""),
                new MicrosoftChatClientFrameActorOptions(
                    new Dictionary<ActorKind, string>(),
                    [ActorKind.SmallModel],
                    auditSink,
                    IncludeSensitiveAuditData: true))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "microsoft_actor_no_audit_session",
            "Echo through Microsoft.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo",
                    "microsoft_actor_no_audit_session",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ],
            WorkflowAuditMode.ResultGraphOnly));

        var result = await runtime.RunUntilBlockedAsync("microsoft_actor_no_audit_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        Assert.Empty(auditSink.Records);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("agentExecutionTraceRequested", out var requested) &&
            requested == "False");
    }

    [Fact]
    public async Task AgentExecutionTraceAuditMode_CapturesMicrosoftChatAuditRecord()
    {
        var auditSink = new InMemoryMicrosoftChatClientAuditSink();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddMicrosoftChatClientActor(
                new StubChatClient("""{"message":"audit capture"}"""),
                new MicrosoftChatClientFrameActorOptions(
                    new Dictionary<ActorKind, string>
                    {
                        [ActorKind.SmallModel] = "audited-model"
                    },
                    [ActorKind.SmallModel],
                    auditSink,
                    IncludeSensitiveAuditData: true))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "microsoft_actor_audit_session",
            "Echo through Microsoft.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo",
                    "microsoft_actor_audit_session",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ],
            WorkflowAuditMode.AgentExecutionTrace));

        var result = await runtime.RunUntilBlockedAsync("microsoft_actor_audit_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        var record = Assert.Single(auditSink.Records);
        Assert.Equal("microsoft_actor_audit_session", record.SessionId);
        Assert.Equal("echo", record.FrameDefinitionId);
        Assert.Equal(WorkflowAuditMode.AgentExecutionTrace, record.AuditMode);
        Assert.True(record.SensitiveDataIncluded);
        Assert.Contains("Frame invocation packet JSON", record.RequestJson);
        Assert.Contains("audit capture", record.ResponseJson);
        Assert.Contains(result.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("agentExecutionTraceCaptured", out var captured) &&
            captured == "True");
    }

    [Fact]
    public async Task DebugStepThroughAuditMode_CapturesMicrosoftChatAuditRecord()
    {
        var auditSink = new InMemoryMicrosoftChatClientAuditSink();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddMicrosoftChatClientActor(
                new StubChatClient("""{"message":"debug audit capture"}"""),
                new MicrosoftChatClientFrameActorOptions(
                    new Dictionary<ActorKind, string>(),
                    [ActorKind.SmallModel],
                    auditSink,
                    IncludeSensitiveAuditData: false))
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "microsoft_actor_debug_audit_session",
            "Echo through Microsoft.",
            [],
            [],
            [
                new WorkItem(
                    "work_echo",
                    "microsoft_actor_debug_audit_session",
                    "EchoWork",
                    WorkItemStatus.Open,
                    "Echo this.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ],
            WorkflowAuditMode.DebugStepThrough));

        var result = await runtime.RunUntilBlockedAsync("microsoft_actor_debug_audit_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        var record = Assert.Single(auditSink.Records);
        Assert.Equal(WorkflowAuditMode.DebugStepThrough, record.AuditMode);
        Assert.False(record.SensitiveDataIncluded);
        Assert.Contains("\"text\": null", record.RequestJson);
        Assert.Contains("\"textLength\"", record.ResponseJson);
        Assert.DoesNotContain("debug audit capture", record.ResponseJson);
    }

    private sealed class StubChatClient : IChatClient
    {
        private readonly string _rawJson;

        public StubChatClient(string rawJson)
        {
            _rawJson = rawJson;
        }

        public List<ChatMessage> Messages { get; } = [];
        public ChatOptions? Options { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> chatMessages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Messages.AddRange(chatMessages);
            Options = options;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, _rawJson))
            {
                ModelId = options?.ModelId,
                Usage = new UsageDetails
                {
                    InputTokenCount = 3,
                    OutputTokenCount = 2
                }
            });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> chatMessages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
