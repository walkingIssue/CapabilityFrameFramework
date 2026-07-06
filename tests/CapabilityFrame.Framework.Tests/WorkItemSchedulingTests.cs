using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Execution;

namespace CapabilityFrame.Framework.Tests;

public sealed class WorkItemSchedulingTests
{
    [Fact]
    public async Task RunUntilBlocked_RespectsWorkItemDependencies()
    {
        var actor = new ScriptedFrameActor()
            .Add("EchoWork", new EchoOutput("first ready dependency"))
            .Add("EchoWork", new EchoOutput("then dependent work"));
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddActor(actor)
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "dependency_order_session",
            "Run dependency ordered work.",
            [],
            [],
            [
                Work(
                    "work_b",
                    "dependency_order_session",
                    createdAt: DateTimeOffset.UtcNow.AddSeconds(-2),
                    schedule: new WorkItemSchedule(
                        groupId: "gather",
                        laneId: "dependent",
                        dependsOnWorkItemIds: ["work_a"])),
                Work(
                    "work_a",
                    "dependency_order_session",
                    createdAt: DateTimeOffset.UtcNow.AddSeconds(-1),
                    schedule: new WorkItemSchedule(
                        groupId: "gather",
                        laneId: "seed"))
            ]));

        var result = await runtime.RunUntilBlockedAsync("dependency_order_session");

        Assert.Equal(RuntimeRunStatus.NoOpenWork, result.Status);
        Assert.Equal(2, result.TurnsExecuted);
        Assert.Equal(["work_a", "work_b"], result.Snapshot.Frames.Select(frame => frame.WorkItemId).ToArray());
        Assert.All(result.Snapshot.WorkItems, work => Assert.Equal(WorkItemStatus.Closed, work.Status));
    }

    [Fact]
    public async Task RunUntilBlocked_WaitsWhenOnlyDependencyBlockedWorkIsOpen()
    {
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddActor(new ScriptedFrameActor())
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "waiting_dependencies_session",
            "Wait for dependencies.",
            [],
            [],
            [
                Work(
                    "work_waiting",
                    "waiting_dependencies_session",
                    schedule: new WorkItemSchedule(
                        groupId: "group_1",
                        laneId: "join",
                        dependsOnWorkItemIds: ["missing_work"]))
            ]));

        var result = await runtime.RunUntilBlockedAsync("waiting_dependencies_session");

        Assert.Equal(RuntimeRunStatus.WaitingForDependencies, result.Status);
        Assert.Equal(0, result.TurnsExecuted);
        Assert.Equal(WorkItemStatus.Open, Assert.Single(result.Snapshot.WorkItems).Status);
    }

    [Fact]
    public async Task RunReadyBatchAsync_ExecutesOnlyTheCurrentReadyFrontier()
    {
        var actor = new ScriptedFrameActor()
            .Add("EchoWork", new EchoOutput("seed lane"))
            .Add("EchoWork", new EchoOutput("independent lane"))
            .Add("EchoWork", new EchoOutput("joined lane"));
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new EchoFrameDefinition())
            .AddActor(actor)
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "ready_batch_session",
            "Run ready frontier.",
            [],
            [],
            [
                Work(
                    "work_a",
                    "ready_batch_session",
                    createdAt: DateTimeOffset.UtcNow.AddSeconds(-3),
                    schedule: new WorkItemSchedule("gather", "seed")),
                Work(
                    "work_b",
                    "ready_batch_session",
                    createdAt: DateTimeOffset.UtcNow.AddSeconds(-2),
                    schedule: new WorkItemSchedule("gather", "join", ["work_a"])),
                Work(
                    "work_c",
                    "ready_batch_session",
                    createdAt: DateTimeOffset.UtcNow.AddSeconds(-1),
                    schedule: new WorkItemSchedule("gather", "independent"))
            ]));

        var firstBatch = await runtime.RunReadyBatchAsync(
            "ready_batch_session",
            maxDegreeOfParallelism: 4);

        Assert.Equal(RuntimeRunStatus.ReadyBatchCompleted, firstBatch.Status);
        Assert.Equal(2, firstBatch.TurnsExecuted);
        Assert.Equal(["work_a", "work_c"], firstBatch.Snapshot.Frames.Select(frame => frame.WorkItemId).ToArray());
        Assert.Equal(WorkItemStatus.Open, firstBatch.Snapshot.WorkItems.Single(work => work.Id == "work_b").Status);

        var secondBatch = await runtime.RunReadyBatchAsync(
            "ready_batch_session",
            maxDegreeOfParallelism: 4);

        Assert.Equal(RuntimeRunStatus.NoOpenWork, secondBatch.Status);
        Assert.Equal(1, secondBatch.TurnsExecuted);
        Assert.Equal(["work_a", "work_c", "work_b"], secondBatch.Snapshot.Frames.Select(frame => frame.WorkItemId).ToArray());
        Assert.All(secondBatch.Snapshot.WorkItems, work => Assert.Equal(WorkItemStatus.Closed, work.Status));
    }

    private static WorkItem Work(
        string id,
        string sessionId,
        DateTimeOffset? createdAt = null,
        WorkItemSchedule? schedule = null)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;
        return new WorkItem(
            id,
            sessionId,
            "EchoWork",
            WorkItemStatus.Open,
            $"Run {id}.",
            1,
            [],
            null,
            null,
            now,
            null,
            null,
            schedule);
    }
}
