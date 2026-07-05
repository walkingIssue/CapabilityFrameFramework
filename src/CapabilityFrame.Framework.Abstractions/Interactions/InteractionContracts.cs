using CapabilityFrame.Framework.Abstractions.Frames;

namespace CapabilityFrame.Framework.Abstractions.Interactions;

public sealed record InteractionSpec(
    string Id,
    string SessionId,
    string FrameId,
    int CreatedAtRevision,
    string Intent,
    IReadOnlyList<InteractionComponent> Components,
    string SubmissionSchemaJson,
    string SpecHash,
    InteractionSpecStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt);

public sealed record InteractionComponent(
    string Id,
    string PrimitiveName,
    string ParamsJson,
    PresentationTokens? Presentation);

public sealed record InteractionSpecDraft(
    string Intent,
    IReadOnlyList<InteractionComponent> Components,
    string SubmissionSchemaJson);

public sealed record InteractionSpecOutput(
    string Intent,
    IReadOnlyList<InteractionComponentOutput> Components)
    : IFrameOutput
{
    public static string ContractVersion => "interaction-spec.v1";
}

public sealed record InteractionComponentOutput(
    string Id,
    string PrimitiveName,
    string ParamsJson,
    PresentationTokens? Presentation = null);

public sealed record PresentationTokens(
    string? Variant,
    string? Accent,
    string? Density,
    string? Emphasis,
    string? IconToken,
    string? ImageRole);

public enum InteractionSpecStatus
{
    Open,
    Submitted,
    Closed,
    Superseded,
    Rejected,
    Expired
}

public sealed record UserSubmission(
    string Id,
    string SessionId,
    string InteractionSpecId,
    int SubmittedAtRevision,
    string SpecHash,
    string PayloadJson,
    UserSubmissionStatus Status,
    IReadOnlyList<string> ValidationErrors,
    DateTimeOffset CreatedAt);

public enum UserSubmissionStatus
{
    Received,
    Accepted,
    Rejected
}
