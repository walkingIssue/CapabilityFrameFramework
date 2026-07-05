namespace CapabilityFrame.Framework.Abstractions.Events;

public sealed record StateEvent(
    string Id,
    string SessionId,
    int FromRevision,
    int ToRevision,
    string EventType,
    string PayloadJson,
    string? SourceFrameId,
    string? SourceArtifactId,
    string? SourceInteractionSpecId,
    string? SourceSubmissionId,
    IReadOnlyList<string> EvidenceRecordIds,
    DateTimeOffset CreatedAt);

public sealed record StateEventDraft(
    string EventType,
    string PayloadJson,
    string? SourceFrameId,
    string? SourceArtifactId,
    string? SourceInteractionSpecId,
    string? SourceSubmissionId,
    IReadOnlyList<string> EvidenceRecordIds);

