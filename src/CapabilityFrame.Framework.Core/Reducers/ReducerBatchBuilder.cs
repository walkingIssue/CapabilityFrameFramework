using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Ids;
using CapabilityFrame.Framework.Core.Serialization;

namespace CapabilityFrame.Framework.Core.Reducers;

public sealed class ReducerBatchBuilder
{
    private readonly string _sessionId;
    private readonly int _revision;
    private readonly IIdGenerator _ids;
    private readonly IGraphPayloadJson _json;
    private readonly List<StateEventDraft> _events = [];
    private readonly List<GraphMutation> _graphMutations = [];
    private readonly List<InteractionSpecDraft> _interactionSpecs = [];
    private readonly List<WorkItemMutation> _workItemMutations = [];
    private readonly List<FrameFlowIntent> _flowIntents = [];

    public ReducerBatchBuilder(
        string sessionId,
        int revision,
        IIdGenerator? ids = null,
        IGraphPayloadJson? json = null)
    {
        _sessionId = string.IsNullOrWhiteSpace(sessionId)
            ? throw new ArgumentException("Session id is required.", nameof(sessionId))
            : sessionId;
        _revision = revision;
        _ids = ids ?? new GuidIdGenerator();
        _json = json ?? new GraphPayloadJson();
    }

    public IReadOnlyList<StateEventDraft> Events => _events;
    public IReadOnlyList<GraphMutation> GraphMutations => _graphMutations;
    public IReadOnlyList<InteractionSpecDraft> InteractionSpecs => _interactionSpecs;
    public IReadOnlyList<WorkItemMutation> WorkItemMutations => _workItemMutations;
    public IReadOnlyList<FrameFlowIntent> FlowIntents => _flowIntents;

    public TypedNode<TPayload> AddNode<TPayload>(
        TPayload payload,
        NodeAuthority authority,
        NodeStatus status,
        IReadOnlyList<string>? sourceArtifactIds = null,
        IReadOnlyList<string>? sourceSubmissionIds = null,
        IReadOnlyList<string>? evidenceRecordIds = null,
        DateTimeOffset? createdAt = null)
        where TPayload : IGraphPayload
    {
        var node = new GraphNode(
            Id: _ids.NewId("node"),
            SessionId: _sessionId,
            Kind: TPayload.Kind,
            SchemaVersion: TPayload.SchemaVersion,
            PayloadJson: _json.Serialize(payload),
            Authority: authority,
            Status: status,
            SourceArtifactIds: sourceArtifactIds ?? [],
            SourceSubmissionIds: sourceSubmissionIds ?? [],
            EvidenceRecordIds: evidenceRecordIds ?? [],
            CreatedAt: createdAt ?? DateTimeOffset.UtcNow,
            UpdatedAt: null);

        _graphMutations.Add(new AddGraphNode(node));
        return new TypedNode<TPayload>(node, payload);
    }

    public GraphEdge AddEdge(
        string fromNodeId,
        string toNodeId,
        string kind,
        string? payloadJson = null,
        DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(fromNodeId))
        {
            throw new ArgumentException("From node id is required.", nameof(fromNodeId));
        }

        if (string.IsNullOrWhiteSpace(toNodeId))
        {
            throw new ArgumentException("To node id is required.", nameof(toNodeId));
        }

        if (string.IsNullOrWhiteSpace(kind))
        {
            throw new ArgumentException("Edge kind is required.", nameof(kind));
        }

        var edge = new GraphEdge(
            Id: _ids.NewId("edge"),
            SessionId: _sessionId,
            FromNodeId: fromNodeId,
            ToNodeId: toNodeId,
            Kind: kind,
            PayloadJson: payloadJson,
            CreatedAt: createdAt ?? DateTimeOffset.UtcNow);

        _graphMutations.Add(new AddGraphEdge(edge));
        return edge;
    }

    public WorkItem AddWorkItem(
        string kind,
        string goal,
        WorkItemStatus status = WorkItemStatus.Open,
        IReadOnlyList<string>? dependsOnNodeIds = null,
        WorkItemSchedule? schedule = null,
        string? sourceNodeId = null,
        string? sourceFrameId = null,
        DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(kind))
        {
            throw new ArgumentException("Work item kind is required.", nameof(kind));
        }

        var now = createdAt ?? DateTimeOffset.UtcNow;
        var workItem = new WorkItem(
            Id: _ids.NewId("work"),
            SessionId: _sessionId,
            Kind: kind,
            Status: status,
            Goal: goal,
            CreatedAtRevision: _revision,
            DependsOnNodeIds: dependsOnNodeIds ?? [],
            SourceNodeId: sourceNodeId,
            SourceFrameId: sourceFrameId,
            CreatedAt: now,
            UpdatedAt: null,
            ClosedAt: status == WorkItemStatus.Closed ? now : null,
            Schedule: schedule);

        _workItemMutations.Add(new AddWorkItem(workItem));
        return workItem;
    }

    public void AddEvent(
        string eventType,
        string payloadJson,
        string? sourceFrameId = null,
        string? sourceArtifactId = null,
        string? sourceInteractionSpecId = null,
        string? sourceSubmissionId = null,
        IReadOnlyList<string>? evidenceRecordIds = null)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new ArgumentException("Event type is required.", nameof(eventType));
        }

        _events.Add(new StateEventDraft(
            eventType,
            payloadJson,
            sourceFrameId,
            sourceArtifactId,
            sourceInteractionSpecId,
            sourceSubmissionId,
            evidenceRecordIds ?? []));
    }

    public void AddInteractionSpec(
        string intent,
        IReadOnlyList<InteractionComponent> components,
        string submissionSchemaJson = "{}")
    {
        if (string.IsNullOrWhiteSpace(intent))
        {
            throw new ArgumentException("Interaction intent is required.", nameof(intent));
        }

        if (components.Count == 0)
        {
            throw new ArgumentException("At least one interaction component is required.", nameof(components));
        }

        _interactionSpecs.Add(new InteractionSpecDraft(
            intent,
            components,
            submissionSchemaJson));
    }

    public void AddFlowIntent(
        string intent,
        string? sourceNodeId = null,
        string? rationale = null,
        IReadOnlyDictionary<string, string>? properties = null)
    {
        if (string.IsNullOrWhiteSpace(intent))
        {
            throw new ArgumentException("Flow intent is required.", nameof(intent));
        }

        _flowIntents.Add(new FrameFlowIntent(
            intent,
            sourceNodeId,
            rationale,
            properties ?? new Dictionary<string, string>()));
    }

    public ReducerResult Build()
    {
        return new ReducerResult(
            _events.ToArray(),
            _graphMutations.ToArray(),
            _interactionSpecs.ToArray(),
            _workItemMutations.ToArray(),
            _flowIntents.ToArray());
    }
}
