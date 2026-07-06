namespace CapabilityFrame.Framework.SqlServer;

internal static class SqlServerRuntimeSchema
{
    public const string CreateSql = """
    IF OBJECT_ID(N'dbo.Sessions', N'U') IS NULL
    CREATE TABLE dbo.Sessions (
        Id nvarchar(128) NOT NULL PRIMARY KEY,
        Revision int NOT NULL,
        Status nvarchar(64) NOT NULL,
        InitialUserQuery nvarchar(max) NULL,
        CreatedAt datetimeoffset NOT NULL,
        UpdatedAt datetimeoffset NOT NULL,
        AuditMode nvarchar(64) NOT NULL DEFAULT N'ResultGraphOnly'
    );

    IF COL_LENGTH(N'dbo.Sessions', N'AuditMode') IS NULL
        ALTER TABLE dbo.Sessions ADD AuditMode nvarchar(64) NOT NULL CONSTRAINT DF_Sessions_AuditMode DEFAULT N'ResultGraphOnly';

    IF OBJECT_ID(N'dbo.GraphNodes', N'U') IS NULL
    CREATE TABLE dbo.GraphNodes (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        Kind nvarchar(256) NOT NULL,
        SchemaVersion nvarchar(64) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        Authority nvarchar(64) NOT NULL,
        Status nvarchar(64) NOT NULL,
        SourceArtifactIdsJson nvarchar(max) NOT NULL,
        SourceSubmissionIdsJson nvarchar(max) NOT NULL,
        EvidenceRecordIdsJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL,
        UpdatedAt datetimeoffset NULL
    ) AS NODE;

    IF OBJECT_ID(N'dbo.GraphEdges', N'U') IS NULL
    CREATE TABLE dbo.GraphEdges (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        FromNodeId nvarchar(128) NOT NULL,
        ToNodeId nvarchar(128) NOT NULL,
        Kind nvarchar(256) NOT NULL,
        PayloadJson nvarchar(max) NULL,
        CreatedAt datetimeoffset NOT NULL
    ) AS EDGE;

    IF OBJECT_ID(N'dbo.WorkItems', N'U') IS NULL
    CREATE TABLE dbo.WorkItems (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        Kind nvarchar(256) NOT NULL,
        Status nvarchar(64) NOT NULL,
        Goal nvarchar(max) NOT NULL,
        CreatedAtRevision int NOT NULL,
        DependsOnNodeIdsJson nvarchar(max) NOT NULL,
        SourceNodeId nvarchar(128) NULL,
        SourceFrameId nvarchar(128) NULL,
        CreatedAt datetimeoffset NOT NULL,
        UpdatedAt datetimeoffset NULL,
        ClosedAt datetimeoffset NULL,
        ScheduleJson nvarchar(max) NOT NULL DEFAULT N'{}'
    );

    IF COL_LENGTH(N'dbo.WorkItems', N'ScheduleJson') IS NULL
        ALTER TABLE dbo.WorkItems ADD ScheduleJson nvarchar(max) NOT NULL CONSTRAINT DF_WorkItems_ScheduleJson DEFAULT N'{}';

    IF OBJECT_ID(N'dbo.CapabilityFrames', N'U') IS NULL
    CREATE TABLE dbo.CapabilityFrames (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        CreatedAtRevision int NOT NULL,
        WorkItemId nvarchar(128) NOT NULL,
        WorkItemKind nvarchar(256) NOT NULL,
        ActiveActor nvarchar(64) NOT NULL,
        Goal nvarchar(max) NOT NULL,
        LocalContextJson nvarchar(max) NOT NULL,
        ManifestJson nvarchar(max) NOT NULL,
        OutputContractJson nvarchar(max) NOT NULL,
        TransitionPolicyJson nvarchar(max) NOT NULL,
        Status nvarchar(64) NOT NULL,
        CreatedAt datetimeoffset NOT NULL,
        ClosedAt datetimeoffset NULL
    );

    IF OBJECT_ID(N'dbo.ModelArtifacts', N'U') IS NULL
    CREATE TABLE dbo.ModelArtifacts (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        FrameId nvarchar(128) NOT NULL,
        Actor nvarchar(64) NOT NULL,
        ArtifactKind nvarchar(256) NOT NULL,
        RawJson nvarchar(max) NOT NULL,
        NormalizedJson nvarchar(max) NOT NULL,
        ValidationStatus nvarchar(64) NOT NULL,
        ValidationErrorsJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.InteractionSpecs', N'U') IS NULL
    CREATE TABLE dbo.InteractionSpecs (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        FrameId nvarchar(128) NOT NULL,
        CreatedAtRevision int NOT NULL,
        Intent nvarchar(256) NOT NULL,
        ComponentsJson nvarchar(max) NOT NULL,
        SubmissionSchemaJson nvarchar(max) NOT NULL,
        SpecHash nvarchar(256) NOT NULL,
        Status nvarchar(64) NOT NULL,
        CreatedAt datetimeoffset NOT NULL,
        ClosedAt datetimeoffset NULL
    );

    IF OBJECT_ID(N'dbo.UserSubmissions', N'U') IS NULL
    CREATE TABLE dbo.UserSubmissions (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        InteractionSpecId nvarchar(128) NOT NULL,
        SubmittedAtRevision int NOT NULL,
        SpecHash nvarchar(256) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        Status nvarchar(64) NOT NULL,
        ValidationErrorsJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.StateEvents', N'U') IS NULL
    CREATE TABLE dbo.StateEvents (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        FromRevision int NOT NULL,
        ToRevision int NOT NULL,
        EventType nvarchar(256) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        SourceFrameId nvarchar(128) NULL,
        SourceArtifactId nvarchar(128) NULL,
        SourceInteractionSpecId nvarchar(128) NULL,
        SourceSubmissionId nvarchar(128) NULL,
        EvidenceRecordIdsJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.TraceRecords', N'U') IS NULL
    CREATE TABLE dbo.TraceRecords (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        Revision int NOT NULL,
        SubjectJson nvarchar(max) NOT NULL,
        Action nvarchar(64) NOT NULL,
        Summary nvarchar(max) NOT NULL,
        CausesJson nvarchar(max) NOT NULL,
        AttributesJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.ReadModelSnapshots', N'U') IS NULL
    CREATE TABLE dbo.ReadModelSnapshots (
        Name nvarchar(256) NOT NULL,
        ScopeId nvarchar(128) NOT NULL,
        Operation nvarchar(64) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        Revision int NOT NULL,
        CausesJson nvarchar(max) NOT NULL,
        UpdatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.ProviderCalls', N'U') IS NULL
    CREATE TABLE dbo.ProviderCalls (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        FrameId nvarchar(128) NULL,
        Provider nvarchar(128) NOT NULL,
        RequestJson nvarchar(max) NOT NULL,
        ResponseJson nvarchar(max) NULL,
        Status nvarchar(64) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.EvidenceRecords', N'U') IS NULL
    CREATE TABLE dbo.EvidenceRecords (
        Id nvarchar(128) NOT NULL,
        SessionId nvarchar(128) NOT NULL,
        Kind nvarchar(256) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF OBJECT_ID(N'dbo.DefinitionBundles', N'U') IS NULL
    CREATE TABLE dbo.DefinitionBundles (
        Id nvarchar(128) NOT NULL,
        BundleHash nvarchar(128) NOT NULL,
        SourcePath nvarchar(max) NULL,
        CompiledJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset NOT NULL
    );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GraphNodes_Session_Kind_Status' AND object_id = OBJECT_ID(N'dbo.GraphNodes'))
        CREATE INDEX IX_GraphNodes_Session_Kind_Status ON dbo.GraphNodes(SessionId, Kind, Status);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GraphEdges_Session_Kind' AND object_id = OBJECT_ID(N'dbo.GraphEdges'))
        CREATE INDEX IX_GraphEdges_Session_Kind ON dbo.GraphEdges(SessionId, Kind);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WorkItems_Session_Status_Kind' AND object_id = OBJECT_ID(N'dbo.WorkItems'))
        CREATE INDEX IX_WorkItems_Session_Status_Kind ON dbo.WorkItems(SessionId, Status, Kind);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StateEvents_Session_ToRevision' AND object_id = OBJECT_ID(N'dbo.StateEvents'))
        CREATE INDEX IX_StateEvents_Session_ToRevision ON dbo.StateEvents(SessionId, ToRevision);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TraceRecords_Session_Revision' AND object_id = OBJECT_ID(N'dbo.TraceRecords'))
        CREATE INDEX IX_TraceRecords_Session_Revision ON dbo.TraceRecords(SessionId, Revision);
    """;
}
