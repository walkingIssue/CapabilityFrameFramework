using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Core.Graph;
using CapabilityFrame.Framework.Core.Serialization;

namespace CapabilityFrame.Framework.Tests;

public sealed class GraphPayloadTests
{
    [Fact]
    public void PayloadRegistry_ResolvesRegisteredPayloadByKindAndVersion()
    {
        var registry = new GraphPayloadRegistry();

        registry.Register<TimeWindowPayload>();

        var descriptor = registry.Resolve("fact.time_window", "v1");
        Assert.Equal(typeof(TimeWindowPayload), descriptor.PayloadType);
        Assert.Equal("fact.time_window", descriptor.Kind);
        Assert.Equal("v1", descriptor.SchemaVersion);
    }

    [Fact]
    public void PayloadRegistry_RejectsConflictingPayloadRegistration()
    {
        var registry = new GraphPayloadRegistry();
        registry.Register<TimeWindowPayload>();

        var error = Assert.Throws<InvalidOperationException>(
            registry.Register<ConflictingTimeWindowPayload>);

        Assert.Contains("already registered", error.Message);
    }

    [Fact]
    public void GraphReader_ReturnsTypedAcceptedNodes()
    {
        var json = new GraphPayloadJson();
        var early = new GraphNode(
            Id: "node_1",
            SessionId: "session_1",
            Kind: TimeWindowPayload.Kind,
            SchemaVersion: TimeWindowPayload.SchemaVersion,
            PayloadJson: json.Serialize(new TimeWindowPayload(new DateOnly(2026, 10, 6), new DateOnly(2026, 10, 18))),
            Authority: NodeAuthority.UserConfirmed,
            Status: NodeStatus.Accepted,
            SourceArtifactIds: [],
            SourceSubmissionIds: ["submission_1"],
            EvidenceRecordIds: [],
            CreatedAt: new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero),
            UpdatedAt: null);
        var rejected = early with
        {
            Id = "node_2",
            PayloadJson = json.Serialize(new TimeWindowPayload(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 5))),
            Status = NodeStatus.Rejected,
            CreatedAt = early.CreatedAt.AddMinutes(1)
        };
        var latest = early with
        {
            Id = "node_3",
            PayloadJson = json.Serialize(new TimeWindowPayload(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 27))),
            CreatedAt = early.CreatedAt.AddMinutes(2)
        };
        var snapshot = new GraphSnapshot(
            "session_1",
            3,
            [early, rejected, latest],
            []);

        var node = snapshot.ReadTyped(json)
            .Of<TimeWindowPayload>()
            .Accepted()
            .Latest();

        Assert.Equal("node_3", node.Id);
        Assert.Equal(new DateOnly(2026, 12, 20), node.Payload.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 27), node.Payload.EndDate);
    }
}

public sealed record TimeWindowPayload(DateOnly StartDate, DateOnly EndDate) : IGraphPayload
{
    public static string Kind => "fact.time_window";
    public static string SchemaVersion => "v1";
}

public sealed record ConflictingTimeWindowPayload(string Value) : IGraphPayload
{
    public static string Kind => "fact.time_window";
    public static string SchemaVersion => "v1";
}
