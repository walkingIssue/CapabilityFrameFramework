namespace CapabilityFrame.Framework.Abstractions.Sessions;

public sealed record FrameworkSession(
    string Id,
    int Revision,
    string Status,
    string? InitialUserQuery,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

