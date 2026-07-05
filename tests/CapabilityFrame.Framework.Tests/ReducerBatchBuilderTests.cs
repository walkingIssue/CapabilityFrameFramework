using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Ids;
using CapabilityFrame.Framework.Core.Reducers;

namespace CapabilityFrame.Framework.Tests;

public sealed class ReducerBatchBuilderTests
{
    [Fact]
    public void ReducerBatchBuilder_AddsTypedNodesEdgesWorkEventsAndFlowIntents()
    {
        var builder = new ReducerBatchBuilder(
            "session_1",
            revision: 4,
            ids: new SequentialIdGenerator());

        var dates = builder.AddNode(
            new TripDatesPayload(new DateOnly(2026, 10, 6), new DateOnly(2026, 10, 18)),
            NodeAuthority.UserConfirmed,
            NodeStatus.Accepted,
            sourceSubmissionIds: ["submission_1"]);
        var question = builder.AddNode(
            new TestOpenQuestionPayload("travel_arrival_context", "Where are you starting from?"),
            NodeAuthority.HarnessDerived,
            NodeStatus.NeedsConfirmation);
        var edge = builder.AddEdge(
            dates.Id,
            question.Id,
            "supports");
        var workItem = builder.AddWorkItem(
            "ClarifyMissingIntent",
            "Ask for travel arrival context.",
            dependsOnNodeIds: [question.Id],
            sourceNodeId: question.Id);

        builder.AddEvent(
            "FactRecorded",
            """{"factKind":"trip_dates"}""",
            sourceSubmissionId: "submission_1");
        builder.AddFlowIntent(
            "needs_user_clarification",
            sourceNodeId: question.Id,
            rationale: "A missing fact blocks projection.");

        var result = builder.Build();

        Assert.Equal("node_1", dates.Id);
        Assert.Equal("node_2", question.Id);
        Assert.Equal("edge_1", edge.Id);
        Assert.Equal("work_1", workItem.Id);

        var nodeMutation = Assert.IsType<AddGraphNode>(result.GraphMutations[0]);
        Assert.Equal(TripDatesPayload.Kind, nodeMutation.Node.Kind);
        Assert.Equal(TripDatesPayload.SchemaVersion, nodeMutation.Node.SchemaVersion);
        Assert.Contains("2026-10-06", nodeMutation.Node.PayloadJson);

        Assert.Contains(result.GraphMutations, mutation => mutation is AddGraphEdge);
        Assert.Contains(result.WorkItemMutations, mutation =>
            mutation is AddWorkItem add
            && add.WorkItem.Kind == "ClarifyMissingIntent"
            && add.WorkItem.Status == WorkItemStatus.Open);
        Assert.Single(result.Events);
        Assert.Equal("FactRecorded", result.Events[0].EventType);
        Assert.Single(result.FlowIntents);
        Assert.Equal("needs_user_clarification", result.FlowIntents[0].Intent);
    }
}

public sealed record TestOpenQuestionPayload(string QuestionKind, string Prompt) : IGraphPayload
{
    public static string Kind => "open_question";
    public static string SchemaVersion => "v1";
}
