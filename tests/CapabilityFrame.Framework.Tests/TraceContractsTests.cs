using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;

namespace CapabilityFrame.Framework.Tests;

public sealed class TraceContractsTests
{
    [Fact]
    public void TraceRecord_CanLinkStateBackToFrameArtifactAndSubmission()
    {
        var record = new TraceRecord(
            "trace_1",
            "session_1",
            7,
            new TraceSubject(TraceSubjectKind.GraphNode, "node_1"),
            TraceAction.Mutated,
            "Accepted a graph node from a reduced submission.",
            [
                new TraceSubject(TraceSubjectKind.CapabilityFrame, "frame_1"),
                new TraceSubject(TraceSubjectKind.ModelArtifact, "artifact_1"),
                new TraceSubject(TraceSubjectKind.UserSubmission, "submission_1")
            ],
            new Dictionary<string, string>
            {
                ["nodeKind"] = "fact.time_window"
            },
            DateTimeOffset.UtcNow);

        Assert.Equal(TraceSubjectKind.GraphNode, record.Subject.Kind);
        Assert.Contains(record.Causes, cause => cause.Kind == TraceSubjectKind.CapabilityFrame);
        Assert.Contains(record.Causes, cause => cause.Kind == TraceSubjectKind.ModelArtifact);
        Assert.Contains(record.Causes, cause => cause.Kind == TraceSubjectKind.UserSubmission);
        Assert.Equal("fact.time_window", record.Attributes["nodeKind"]);
    }

    [Fact]
    public void TraceHookContext_CarriesSessionAndRecord()
    {
        var session = new FrameworkSession(
            "session_1",
            7,
            "Active",
            "Do a piece of work.",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
        var record = new TraceRecord(
            "trace_1",
            session.Id,
            session.Revision,
            new TraceSubject(TraceSubjectKind.WorkItem, "work_1"),
            TraceAction.Routed,
            "Opened follow-up work.",
            [],
            new Dictionary<string, string>(),
            DateTimeOffset.UtcNow);

        var context = new TraceHookContext(
            session,
            record,
            Frame: null,
            WorkItem: null,
            Artifact: null,
            InteractionSpec: null,
            Submission: null,
            StateEvent: null,
            Graph: null);

        Assert.Equal(session.Id, context.Session.Id);
        Assert.Equal(record.Id, context.Record.Id);
    }
}
