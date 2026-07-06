using System.Data;
using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Builder;
using CapabilityFrame.Framework.Runtime.Execution;
using CapabilityFrame.Framework.Runtime.Stores;
using Dapper;
using Microsoft.Data.SqlClient;

namespace CapabilityFrame.Framework.SqlServer;

public sealed class SqlServerRuntimeStore : IRuntimeStore
{
    private readonly string _connectionString;
    private readonly JsonSerializerOptions _jsonOptions;

    public SqlServerRuntimeStore(string connectionString)
        : this(connectionString, new JsonSerializerOptions(JsonSerializerDefaults.Web), ensureSchema: true)
    {
    }

    public SqlServerRuntimeStore(
        string connectionString,
        JsonSerializerOptions jsonOptions,
        bool ensureSchema)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("SQL Server connection string is required.", nameof(connectionString));
        }

        _connectionString = connectionString;
        _jsonOptions = jsonOptions ?? throw new ArgumentNullException(nameof(jsonOptions));
        if (ensureSchema)
        {
            EnsureSchema();
        }
    }

    public RuntimeStoreMode Mode => RuntimeStoreMode.SqlServer;

    public FrameworkSession Start(StartSessionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SessionId))
        {
            throw new ArgumentException("Session id is required.", nameof(request));
        }

        using var connection = OpenConnection();
        if (connection.ExecuteScalar<int>(
            "SELECT COUNT(1) FROM dbo.Sessions WHERE Id = @SessionId",
            new { request.SessionId }) > 0)
        {
            throw new InvalidOperationException($"Session '{request.SessionId}' already exists.");
        }

        var now = DateTimeOffset.UtcNow;
        var session = new FrameworkSession(
            request.SessionId,
            1,
            "Active",
            request.InitialUserQuery,
            now,
            now,
            request.AuditMode);
        Save(new RuntimeSessionState(
            session,
            request.InitialNodes.ToList(),
            request.InitialEdges.ToList(),
            request.InitialWorkItems.ToList()));
        return session;
    }

    public RuntimeSessionState GetState(string sessionId)
    {
        using var connection = OpenConnection();
        var session = connection.QuerySingleOrDefault<SessionRow>(
            "SELECT * FROM dbo.Sessions WHERE Id = @SessionId",
            new { SessionId = sessionId })
            ?? throw new KeyNotFoundException($"Session '{sessionId}' was not found.");

        var state = new RuntimeSessionState(
            new FrameworkSession(
                session.Id,
                session.Revision,
                session.Status,
                session.InitialUserQuery,
                session.CreatedAt,
                session.UpdatedAt,
                Enum.Parse<WorkflowAuditMode>(session.AuditMode)),
            connection.Query<GraphNodeRow>(
                    "SELECT * FROM dbo.GraphNodes WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                    new { SessionId = sessionId })
                .Select(ToGraphNode)
                .ToList(),
            connection.Query<GraphEdgeRow>(
                    "SELECT Id, SessionId, FromNodeId, ToNodeId, Kind, PayloadJson, CreatedAt FROM dbo.GraphEdges WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                    new { SessionId = sessionId })
                .Select(ToGraphEdge)
                .ToList(),
            connection.Query<WorkItemRow>(
                    "SELECT * FROM dbo.WorkItems WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                    new { SessionId = sessionId })
                .Select(ToWorkItem)
                .ToList());

        state.Frames.AddRange(connection.Query<FrameRow>(
                "SELECT * FROM dbo.CapabilityFrames WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                new { SessionId = sessionId })
            .Select(ToFrame));
        state.Artifacts.AddRange(connection.Query<ArtifactRow>(
                "SELECT * FROM dbo.ModelArtifacts WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                new { SessionId = sessionId })
            .Select(ToArtifact));
        state.InteractionSpecs.AddRange(connection.Query<InteractionSpecRow>(
                "SELECT * FROM dbo.InteractionSpecs WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                new { SessionId = sessionId })
            .Select(ToInteractionSpec));
        state.UserSubmissions.AddRange(connection.Query<UserSubmissionRow>(
                "SELECT * FROM dbo.UserSubmissions WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                new { SessionId = sessionId })
            .Select(ToUserSubmission));
        state.StateEvents.AddRange(connection.Query<StateEventRow>(
                "SELECT * FROM dbo.StateEvents WHERE SessionId = @SessionId ORDER BY ToRevision, Id",
                new { SessionId = sessionId })
            .Select(ToStateEvent));
        state.Trace.AddRange(connection.Query<TraceRow>(
                "SELECT * FROM dbo.TraceRecords WHERE SessionId = @SessionId ORDER BY CreatedAt, Id",
                new { SessionId = sessionId })
            .Select(ToTraceRecord));
        state.ReadModelPatches.AddRange(connection.Query<ReadModelPatchRow>(
                "SELECT * FROM dbo.ReadModelSnapshots WHERE ScopeId = @SessionId ORDER BY UpdatedAt, Name",
                new { SessionId = sessionId })
            .Select(ToReadModelPatch));

        return state;
    }

    public RuntimeSnapshot Snapshot(string sessionId)
    {
        return GetState(sessionId).Snapshot();
    }

    public void Save(RuntimeSessionState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        DeleteSessionRows(connection, transaction, state.Session.Id);
        InsertSession(connection, transaction, state.Session);
        foreach (var node in state.Nodes)
        {
            InsertGraphNode(connection, transaction, node);
        }

        foreach (var edge in state.Edges)
        {
            InsertGraphEdge(connection, transaction, edge);
        }

        foreach (var workItem in state.WorkItems)
        {
            InsertWorkItem(connection, transaction, workItem);
        }

        foreach (var frame in state.Frames)
        {
            InsertFrame(connection, transaction, frame);
        }

        foreach (var artifact in state.Artifacts)
        {
            InsertArtifact(connection, transaction, artifact);
        }

        foreach (var spec in state.InteractionSpecs)
        {
            InsertInteractionSpec(connection, transaction, spec);
        }

        foreach (var submission in state.UserSubmissions)
        {
            InsertUserSubmission(connection, transaction, submission);
        }

        foreach (var stateEvent in state.StateEvents)
        {
            InsertStateEvent(connection, transaction, stateEvent);
        }

        foreach (var trace in state.Trace)
        {
            InsertTrace(connection, transaction, trace);
        }

        foreach (var patch in state.ReadModelPatches)
        {
            InsertReadModelPatch(connection, transaction, patch, state.Session.Revision);
        }

        transaction.Commit();
    }

    private SqlConnection OpenConnection()
    {
        var connection = new SqlConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void EnsureSchema()
    {
        using var connection = OpenConnection();
        connection.Execute(SqlServerRuntimeSchema.CreateSql);
    }

    private static void DeleteSessionRows(SqlConnection connection, IDbTransaction transaction, string sessionId)
    {
        var args = new { SessionId = sessionId };
        connection.Execute("DELETE FROM dbo.ReadModelSnapshots WHERE ScopeId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.TraceRecords WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.StateEvents WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.UserSubmissions WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.InteractionSpecs WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.ModelArtifacts WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.CapabilityFrames WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.WorkItems WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.GraphEdges WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.GraphNodes WHERE SessionId = @SessionId", args, transaction);
        connection.Execute("DELETE FROM dbo.Sessions WHERE Id = @SessionId", args, transaction);
    }

    private void InsertSession(SqlConnection connection, IDbTransaction transaction, FrameworkSession session)
    {
        connection.Execute(
            """
            INSERT INTO dbo.Sessions (Id, Revision, Status, InitialUserQuery, CreatedAt, UpdatedAt, AuditMode)
            VALUES (@Id, @Revision, @Status, @InitialUserQuery, @CreatedAt, @UpdatedAt, @AuditMode)
            """,
            new
            {
                session.Id,
                session.Revision,
                session.Status,
                session.InitialUserQuery,
                session.CreatedAt,
                session.UpdatedAt,
                AuditMode = session.AuditMode.ToString()
            },
            transaction);
    }

    private void InsertGraphNode(SqlConnection connection, IDbTransaction transaction, GraphNode node)
    {
        connection.Execute(
            """
            INSERT INTO dbo.GraphNodes
                (Id, SessionId, Kind, SchemaVersion, PayloadJson, Authority, Status, SourceArtifactIdsJson, SourceSubmissionIdsJson, EvidenceRecordIdsJson, CreatedAt, UpdatedAt)
            VALUES
                (@Id, @SessionId, @Kind, @SchemaVersion, @PayloadJson, @Authority, @Status, @SourceArtifactIdsJson, @SourceSubmissionIdsJson, @EvidenceRecordIdsJson, @CreatedAt, @UpdatedAt)
            """,
            new
            {
                node.Id,
                node.SessionId,
                node.Kind,
                node.SchemaVersion,
                node.PayloadJson,
                Authority = node.Authority.ToString(),
                Status = node.Status.ToString(),
                SourceArtifactIdsJson = ToJson(node.SourceArtifactIds),
                SourceSubmissionIdsJson = ToJson(node.SourceSubmissionIds),
                EvidenceRecordIdsJson = ToJson(node.EvidenceRecordIds),
                node.CreatedAt,
                node.UpdatedAt
            },
            transaction);
    }

    private void InsertGraphEdge(SqlConnection connection, IDbTransaction transaction, GraphEdge edge)
    {
        connection.Execute(
            """
            INSERT INTO dbo.GraphEdges ($from_id, $to_id, Id, SessionId, FromNodeId, ToNodeId, Kind, PayloadJson, CreatedAt)
            SELECT source.$node_id, target.$node_id, @Id, @SessionId, @FromNodeId, @ToNodeId, @Kind, @PayloadJson, @CreatedAt
            FROM dbo.GraphNodes source, dbo.GraphNodes target
            WHERE source.SessionId = @SessionId
              AND target.SessionId = @SessionId
              AND source.Id = @FromNodeId
              AND target.Id = @ToNodeId
            """,
            edge,
            transaction);
    }

    private void InsertWorkItem(SqlConnection connection, IDbTransaction transaction, WorkItem workItem)
    {
        connection.Execute(
            """
            INSERT INTO dbo.WorkItems
                (Id, SessionId, Kind, Status, Goal, CreatedAtRevision, DependsOnNodeIdsJson, SourceNodeId, SourceFrameId, CreatedAt, UpdatedAt, ClosedAt, ScheduleJson)
            VALUES
                (@Id, @SessionId, @Kind, @Status, @Goal, @CreatedAtRevision, @DependsOnNodeIdsJson, @SourceNodeId, @SourceFrameId, @CreatedAt, @UpdatedAt, @ClosedAt, @ScheduleJson)
            """,
            new
            {
                workItem.Id,
                workItem.SessionId,
                workItem.Kind,
                Status = workItem.Status.ToString(),
                workItem.Goal,
                workItem.CreatedAtRevision,
                DependsOnNodeIdsJson = ToJson(workItem.DependsOnNodeIds),
                workItem.SourceNodeId,
                workItem.SourceFrameId,
                workItem.CreatedAt,
                workItem.UpdatedAt,
                workItem.ClosedAt,
                ScheduleJson = ToJson(workItem.Schedule ?? new WorkItemSchedule())
            },
            transaction);
    }

    private void InsertFrame(SqlConnection connection, IDbTransaction transaction, CapabilityFrameEnvelope frame)
    {
        connection.Execute(
            """
            INSERT INTO dbo.CapabilityFrames
                (Id, SessionId, CreatedAtRevision, WorkItemId, WorkItemKind, ActiveActor, Goal, LocalContextJson, ManifestJson, OutputContractJson, TransitionPolicyJson, Status, CreatedAt, ClosedAt)
            VALUES
                (@Id, @SessionId, @CreatedAtRevision, @WorkItemId, @WorkItemKind, @ActiveActor, @Goal, @LocalContextJson, @ManifestJson, @OutputContractJson, @TransitionPolicyJson, @Status, @CreatedAt, @ClosedAt)
            """,
            new
            {
                frame.Id,
                frame.SessionId,
                frame.CreatedAtRevision,
                frame.WorkItemId,
                frame.WorkItemKind,
                ActiveActor = frame.ActiveActor.ToString(),
                frame.Goal,
                frame.LocalContextJson,
                ManifestJson = ToJson(frame.Manifest),
                OutputContractJson = ToJson(frame.OutputContract),
                TransitionPolicyJson = ToJson(frame.TransitionPolicy),
                Status = frame.Status.ToString(),
                frame.CreatedAt,
                frame.ClosedAt
            },
            transaction);
    }

    private void InsertArtifact(SqlConnection connection, IDbTransaction transaction, ModelArtifact artifact)
    {
        connection.Execute(
            """
            INSERT INTO dbo.ModelArtifacts
                (Id, SessionId, FrameId, Actor, ArtifactKind, RawJson, NormalizedJson, ValidationStatus, ValidationErrorsJson, CreatedAt)
            VALUES
                (@Id, @SessionId, @FrameId, @Actor, @ArtifactKind, @RawJson, @NormalizedJson, @ValidationStatus, @ValidationErrorsJson, @CreatedAt)
            """,
            new
            {
                artifact.Id,
                artifact.SessionId,
                artifact.FrameId,
                Actor = artifact.SourceActor.ToString(),
                ArtifactKind = artifact.Kind,
                artifact.RawJson,
                artifact.NormalizedJson,
                ValidationStatus = artifact.ValidationStatus.ToString(),
                ValidationErrorsJson = ToJson(artifact.ValidationErrors),
                artifact.CreatedAt
            },
            transaction);
    }

    private void InsertInteractionSpec(SqlConnection connection, IDbTransaction transaction, InteractionSpec spec)
    {
        connection.Execute(
            """
            INSERT INTO dbo.InteractionSpecs
                (Id, SessionId, FrameId, CreatedAtRevision, Intent, ComponentsJson, SubmissionSchemaJson, SpecHash, Status, CreatedAt, ClosedAt)
            VALUES
                (@Id, @SessionId, @FrameId, @CreatedAtRevision, @Intent, @ComponentsJson, @SubmissionSchemaJson, @SpecHash, @Status, @CreatedAt, @ClosedAt)
            """,
            new
            {
                spec.Id,
                spec.SessionId,
                spec.FrameId,
                spec.CreatedAtRevision,
                spec.Intent,
                ComponentsJson = ToJson(spec.Components),
                spec.SubmissionSchemaJson,
                spec.SpecHash,
                Status = spec.Status.ToString(),
                spec.CreatedAt,
                spec.ClosedAt
            },
            transaction);
    }

    private void InsertUserSubmission(SqlConnection connection, IDbTransaction transaction, UserSubmission submission)
    {
        connection.Execute(
            """
            INSERT INTO dbo.UserSubmissions
                (Id, SessionId, InteractionSpecId, SubmittedAtRevision, SpecHash, PayloadJson, Status, ValidationErrorsJson, CreatedAt)
            VALUES
                (@Id, @SessionId, @InteractionSpecId, @SubmittedAtRevision, @SpecHash, @PayloadJson, @Status, @ValidationErrorsJson, @CreatedAt)
            """,
            new
            {
                submission.Id,
                submission.SessionId,
                submission.InteractionSpecId,
                submission.SubmittedAtRevision,
                submission.SpecHash,
                submission.PayloadJson,
                Status = submission.Status.ToString(),
                ValidationErrorsJson = ToJson(submission.ValidationErrors),
                submission.CreatedAt
            },
            transaction);
    }

    private void InsertStateEvent(SqlConnection connection, IDbTransaction transaction, StateEvent stateEvent)
    {
        connection.Execute(
            """
            INSERT INTO dbo.StateEvents
                (Id, SessionId, FromRevision, ToRevision, EventType, PayloadJson, SourceFrameId, SourceArtifactId, SourceInteractionSpecId, SourceSubmissionId, EvidenceRecordIdsJson, CreatedAt)
            VALUES
                (@Id, @SessionId, @FromRevision, @ToRevision, @EventType, @PayloadJson, @SourceFrameId, @SourceArtifactId, @SourceInteractionSpecId, @SourceSubmissionId, @EvidenceRecordIdsJson, @CreatedAt)
            """,
            new
            {
                stateEvent.Id,
                stateEvent.SessionId,
                stateEvent.FromRevision,
                stateEvent.ToRevision,
                stateEvent.EventType,
                stateEvent.PayloadJson,
                stateEvent.SourceFrameId,
                stateEvent.SourceArtifactId,
                stateEvent.SourceInteractionSpecId,
                stateEvent.SourceSubmissionId,
                EvidenceRecordIdsJson = ToJson(stateEvent.EvidenceRecordIds),
                stateEvent.CreatedAt
            },
            transaction);
    }

    private void InsertTrace(SqlConnection connection, IDbTransaction transaction, TraceRecord trace)
    {
        connection.Execute(
            """
            INSERT INTO dbo.TraceRecords
                (Id, SessionId, Revision, SubjectJson, Action, Summary, CausesJson, AttributesJson, CreatedAt)
            VALUES
                (@Id, @SessionId, @Revision, @SubjectJson, @Action, @Summary, @CausesJson, @AttributesJson, @CreatedAt)
            """,
            new
            {
                trace.Id,
                trace.SessionId,
                trace.Revision,
                SubjectJson = ToJson(trace.Subject),
                Action = trace.Action.ToString(),
                trace.Summary,
                CausesJson = ToJson(trace.Causes),
                AttributesJson = ToJson(trace.Attributes),
                trace.CreatedAt
            },
            transaction);
    }

    private void InsertReadModelPatch(SqlConnection connection, IDbTransaction transaction, ReadModelPatch patch, int revision)
    {
        connection.Execute(
            """
            INSERT INTO dbo.ReadModelSnapshots
                (Name, ScopeId, Operation, PayloadJson, Revision, CausesJson, UpdatedAt)
            VALUES
                (@Name, @ScopeId, @Operation, @PayloadJson, @Revision, @CausesJson, @UpdatedAt)
            """,
            new
            {
                patch.Key.Name,
                patch.Key.ScopeId,
                patch.Operation,
                patch.PayloadJson,
                Revision = revision,
                CausesJson = ToJson(patch.Causes),
                UpdatedAt = DateTimeOffset.UtcNow
            },
            transaction);
    }

    private GraphNode ToGraphNode(GraphNodeRow row)
    {
        return new GraphNode(
            row.Id,
            row.SessionId,
            row.Kind,
            row.SchemaVersion,
            row.PayloadJson,
            Enum.Parse<NodeAuthority>(row.Authority),
            Enum.Parse<NodeStatus>(row.Status),
            FromJson<IReadOnlyList<string>>(row.SourceArtifactIdsJson) ?? [],
            FromJson<IReadOnlyList<string>>(row.SourceSubmissionIdsJson) ?? [],
            FromJson<IReadOnlyList<string>>(row.EvidenceRecordIdsJson) ?? [],
            row.CreatedAt,
            row.UpdatedAt);
    }

    private static GraphEdge ToGraphEdge(GraphEdgeRow row)
    {
        return new GraphEdge(
            row.Id,
            row.SessionId,
            row.FromNodeId,
            row.ToNodeId,
            row.Kind,
            row.PayloadJson,
            row.CreatedAt);
    }

    private WorkItem ToWorkItem(WorkItemRow row)
    {
        return new WorkItem(
            row.Id,
            row.SessionId,
            row.Kind,
            Enum.Parse<WorkItemStatus>(row.Status),
            row.Goal,
            row.CreatedAtRevision,
            FromJson<IReadOnlyList<string>>(row.DependsOnNodeIdsJson) ?? [],
            row.SourceNodeId,
            row.SourceFrameId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ClosedAt,
            FromJson<WorkItemSchedule>(row.ScheduleJson));
    }

    private CapabilityFrameEnvelope ToFrame(FrameRow row)
    {
        return new CapabilityFrameEnvelope(
            row.Id,
            row.SessionId,
            row.CreatedAtRevision,
            row.WorkItemId,
            row.WorkItemKind,
            Enum.Parse<ActorKind>(row.ActiveActor),
            row.Goal,
            row.LocalContextJson,
            FromJson<CapabilityManifest>(row.ManifestJson) ?? throw InvalidJson(row.Id),
            FromJson<OutputContract>(row.OutputContractJson) ?? throw InvalidJson(row.Id),
            FromJson<TransitionPolicy>(row.TransitionPolicyJson) ?? throw InvalidJson(row.Id),
            Enum.Parse<FrameStatus>(row.Status),
            row.CreatedAt,
            row.ClosedAt);
    }

    private ModelArtifact ToArtifact(ArtifactRow row)
    {
        return new ModelArtifact(
            row.Id,
            row.SessionId,
            row.FrameId,
            Enum.Parse<ActorKind>(row.Actor),
            row.ArtifactKind,
            row.RawJson,
            row.NormalizedJson,
            Enum.Parse<ArtifactValidationStatus>(row.ValidationStatus),
            FromJson<IReadOnlyList<string>>(row.ValidationErrorsJson) ?? [],
            row.CreatedAt);
    }

    private InteractionSpec ToInteractionSpec(InteractionSpecRow row)
    {
        return new InteractionSpec(
            row.Id,
            row.SessionId,
            row.FrameId,
            row.CreatedAtRevision,
            row.Intent,
            FromJson<IReadOnlyList<InteractionComponent>>(row.ComponentsJson) ?? [],
            row.SubmissionSchemaJson,
            row.SpecHash,
            Enum.Parse<InteractionSpecStatus>(row.Status),
            row.CreatedAt,
            row.ClosedAt);
    }

    private UserSubmission ToUserSubmission(UserSubmissionRow row)
    {
        return new UserSubmission(
            row.Id,
            row.SessionId,
            row.InteractionSpecId,
            row.SubmittedAtRevision,
            row.SpecHash,
            row.PayloadJson,
            Enum.Parse<UserSubmissionStatus>(row.Status),
            FromJson<IReadOnlyList<string>>(row.ValidationErrorsJson) ?? [],
            row.CreatedAt);
    }

    private StateEvent ToStateEvent(StateEventRow row)
    {
        return new StateEvent(
            row.Id,
            row.SessionId,
            row.FromRevision,
            row.ToRevision,
            row.EventType,
            row.PayloadJson,
            row.SourceFrameId,
            row.SourceArtifactId,
            row.SourceInteractionSpecId,
            row.SourceSubmissionId,
            FromJson<IReadOnlyList<string>>(row.EvidenceRecordIdsJson) ?? [],
            row.CreatedAt);
    }

    private TraceRecord ToTraceRecord(TraceRow row)
    {
        return new TraceRecord(
            row.Id,
            row.SessionId,
            row.Revision,
            FromJson<TraceSubject>(row.SubjectJson) ?? throw InvalidJson(row.Id),
            Enum.Parse<TraceAction>(row.Action),
            row.Summary,
            FromJson<IReadOnlyList<TraceSubject>>(row.CausesJson) ?? [],
            FromJson<IReadOnlyDictionary<string, string>>(row.AttributesJson) ?? new Dictionary<string, string>(),
            row.CreatedAt);
    }

    private ReadModelPatch ToReadModelPatch(ReadModelPatchRow row)
    {
        return new ReadModelPatch(
            new ReadModelKey(row.Name, row.ScopeId),
            row.Operation,
            row.PayloadJson,
            FromJson<IReadOnlyList<TraceSubject>>(row.CausesJson) ?? []);
    }

    private static InvalidOperationException InvalidJson(string id)
    {
        return new InvalidOperationException($"Stored row '{id}' contains invalid framework JSON.");
    }

    private string ToJson<T>(T value)
    {
        return JsonSerializer.Serialize(value, _jsonOptions);
    }

    private T? FromJson<T>(string value)
    {
        return JsonSerializer.Deserialize<T>(value, _jsonOptions);
    }

    private sealed class SessionRow
    {
        public string Id { get; init; } = "";
        public int Revision { get; init; }
        public string Status { get; init; } = "";
        public string? InitialUserQuery { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public string AuditMode { get; init; } = nameof(WorkflowAuditMode.ResultGraphOnly);
    }

    private sealed class GraphNodeRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string Kind { get; init; } = "";
        public string SchemaVersion { get; init; } = "";
        public string PayloadJson { get; init; } = "";
        public string Authority { get; init; } = "";
        public string Status { get; init; } = "";
        public string SourceArtifactIdsJson { get; init; } = "[]";
        public string SourceSubmissionIdsJson { get; init; } = "[]";
        public string EvidenceRecordIdsJson { get; init; } = "[]";
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? UpdatedAt { get; init; }
    }

    private sealed class GraphEdgeRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string FromNodeId { get; init; } = "";
        public string ToNodeId { get; init; } = "";
        public string Kind { get; init; } = "";
        public string? PayloadJson { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class WorkItemRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Status { get; init; } = "";
        public string Goal { get; init; } = "";
        public int CreatedAtRevision { get; init; }
        public string DependsOnNodeIdsJson { get; init; } = "[]";
        public string? SourceNodeId { get; init; }
        public string? SourceFrameId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? UpdatedAt { get; init; }
        public DateTimeOffset? ClosedAt { get; init; }
        public string ScheduleJson { get; init; } = "{}";
    }

    private sealed class FrameRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public int CreatedAtRevision { get; init; }
        public string WorkItemId { get; init; } = "";
        public string WorkItemKind { get; init; } = "";
        public string ActiveActor { get; init; } = "";
        public string Goal { get; init; } = "";
        public string LocalContextJson { get; init; } = "{}";
        public string ManifestJson { get; init; } = "{}";
        public string OutputContractJson { get; init; } = "{}";
        public string TransitionPolicyJson { get; init; } = "{}";
        public string Status { get; init; } = "";
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ClosedAt { get; init; }
    }

    private sealed class ArtifactRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string FrameId { get; init; } = "";
        public string Actor { get; init; } = "";
        public string ArtifactKind { get; init; } = "";
        public string RawJson { get; init; } = "";
        public string NormalizedJson { get; init; } = "";
        public string ValidationStatus { get; init; } = "";
        public string ValidationErrorsJson { get; init; } = "[]";
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class InteractionSpecRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string FrameId { get; init; } = "";
        public int CreatedAtRevision { get; init; }
        public string Intent { get; init; } = "";
        public string ComponentsJson { get; init; } = "[]";
        public string SubmissionSchemaJson { get; init; } = "{}";
        public string SpecHash { get; init; } = "";
        public string Status { get; init; } = "";
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ClosedAt { get; init; }
    }

    private sealed class UserSubmissionRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string InteractionSpecId { get; init; } = "";
        public int SubmittedAtRevision { get; init; }
        public string SpecHash { get; init; } = "";
        public string PayloadJson { get; init; } = "";
        public string Status { get; init; } = "";
        public string ValidationErrorsJson { get; init; } = "[]";
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class StateEventRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public int FromRevision { get; init; }
        public int ToRevision { get; init; }
        public string EventType { get; init; } = "";
        public string PayloadJson { get; init; } = "";
        public string? SourceFrameId { get; init; }
        public string? SourceArtifactId { get; init; }
        public string? SourceInteractionSpecId { get; init; }
        public string? SourceSubmissionId { get; init; }
        public string EvidenceRecordIdsJson { get; init; } = "[]";
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class TraceRow
    {
        public string Id { get; init; } = "";
        public string SessionId { get; init; } = "";
        public int Revision { get; init; }
        public string SubjectJson { get; init; } = "{}";
        public string Action { get; init; } = "";
        public string Summary { get; init; } = "";
        public string CausesJson { get; init; } = "[]";
        public string AttributesJson { get; init; } = "{}";
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class ReadModelPatchRow
    {
        public string Name { get; init; } = "";
        public string ScopeId { get; init; } = "";
        public string Operation { get; init; } = "";
        public string PayloadJson { get; init; } = "";
        public string CausesJson { get; init; } = "[]";
    }
}

public static class SqlServerRuntimeStoreBuilderExtensions
{
    public static ICapabilityFrameBuilder UseSqlServerStores(
        this ICapabilityFrameBuilder builder,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseRuntimeStore(new SqlServerRuntimeStore(connectionString));
    }
}
