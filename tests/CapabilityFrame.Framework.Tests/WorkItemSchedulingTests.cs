using System.Text.Json;
using CapabilityFrame.Framework.Authoring;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Graph;
using CapabilityFrame.Framework.Core.Reducers;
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

    [Fact]
    public async Task CompiledYamlDeployment_RunsScheduledParallelWorkflow()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: scheduled.parallel-smoke
        frames:
          - definitionType: {{typeof(EchoFrameDefinition).FullName}}
        deployment:
          workItems:
            - id: collect_accessibility
              workItemKind: EchoWork
              goal: Collect accessibility constraints.
              schedule:
                groupId: intake
                laneId: accessibility
                executionKind: Background
            - id: collect_timing
              workItemKind: EchoWork
              goal: Collect timing constraints.
              schedule:
                groupId: intake
                laneId: timing
                executionKind: Background
            - id: synthesize_constraints
              workItemKind: EchoWork
              goal: Synthesize the independent constraint lanes.
              schedule:
                groupId: intake
                laneId: synthesis
                dependsOnWorkItemIds:
                  - collect_accessibility
                  - collect_timing
                joinPolicy: All
                executionKind: Foreground
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(EchoFrameDefinition).Assembly]
            });
        var actor = new ScriptedFrameActor()
            .Add("EchoWork", new EchoOutput("accessibility lane done"))
            .Add("EchoWork", new EchoOutput("timing lane done"))
            .Add("EchoWork", new EchoOutput("synthesis lane done"));
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddCompiledModule(module)
            .AddActor(actor)
            .Build();

        Assert.True(module.IsValid, string.Join(Environment.NewLine, module.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")));
        Assert.Equal(3, module.Deployment.InitialWorkItems.Count);
        var joinSchedule = module.Deployment.InitialWorkItems[2].Schedule;
        Assert.NotNull(joinSchedule);
        Assert.Equal(
            ["collect_accessibility", "collect_timing"],
            joinSchedule!.DependsOnWorkItemIds.ToArray());

        await runtime.StartSessionAsync(new StartSessionRequest(
            "compiled_scheduled_parallel_session",
            "Run scheduled parallel smoke workflow.",
            [],
            [],
            module.Deployment.CreateInitialWorkItems("compiled_scheduled_parallel_session")));

        var firstBatch = await runtime.RunReadyBatchAsync(
            "compiled_scheduled_parallel_session",
            maxDegreeOfParallelism: 8);

        Assert.Equal(RuntimeRunStatus.ReadyBatchCompleted, firstBatch.Status);
        Assert.Equal(2, firstBatch.TurnsExecuted);
        Assert.Equal(
            ["collect_accessibility", "collect_timing"],
            firstBatch.Snapshot.Frames.Select(frame => frame.WorkItemId).ToArray());
        Assert.Equal(WorkItemStatus.Open, firstBatch.Snapshot.WorkItems.Single(work => work.Id == "synthesize_constraints").Status);

        var secondBatch = await runtime.RunReadyBatchAsync(
            "compiled_scheduled_parallel_session",
            maxDegreeOfParallelism: 8);

        Assert.Equal(RuntimeRunStatus.NoOpenWork, secondBatch.Status);
        Assert.Equal(1, secondBatch.TurnsExecuted);
        Assert.Equal(
            ["collect_accessibility", "collect_timing", "synthesize_constraints"],
            secondBatch.Snapshot.Frames.Select(frame => frame.WorkItemId).ToArray());
        Assert.All(secondBatch.Snapshot.WorkItems, work => Assert.Equal(WorkItemStatus.Closed, work.Status));
    }

    [Fact]
    public async Task CompiledYamlDeployment_RunsDeferredBarrierFanOutFanInWorkflow()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: scheduled.barrier-smoke
        frames:
          - definitionType: {{typeof(BarrierLaneFrameDefinition).FullName}}
          - definitionType: {{typeof(BarrierJoinFrameDefinition).FullName}}
        deployment:
          workItems:
            - id: source_a
              workItemKind: BarrierLaneWork
              goal: Produce lane A artifact.
              schedule:
                groupId: research_batch
                epochId: epoch_1
                laneId: lane_a
                executionKind: Background
                reductionMode: DeferredToBarrier
            - id: source_b
              workItemKind: BarrierLaneWork
              goal: Produce lane B artifact.
              schedule:
                groupId: research_batch
                epochId: epoch_1
                laneId: lane_b
                executionKind: Background
                reductionMode: DeferredToBarrier
            - id: join_sources
              workItemKind: BarrierJoinWork
              goal: Join deferred lane artifacts.
              schedule:
                groupId: research_batch
                epochId: epoch_1
                laneId: join
                dependsOnWorkItemIds:
                  - source_a
                  - source_b
                joinPolicy: All
                executionKind: Foreground
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(BarrierLaneFrameDefinition).Assembly]
            });
        var actor = new ScriptedFrameActor()
            .Add("BarrierLaneWork", new EchoOutput("lane A artifact"))
            .Add("BarrierLaneWork", new EchoOutput("lane B artifact"))
            .Add("BarrierJoinWork", new EchoOutput("joined artifacts"));
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddCompiledModule(module)
            .AddActor(actor)
            .Build();

        Assert.True(module.IsValid, string.Join(Environment.NewLine, module.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")));
        Assert.Equal(WorkItemReductionMode.DeferredToBarrier, module.Deployment.InitialWorkItems[0].Schedule?.ReductionMode);
        Assert.Equal("epoch_1", module.Deployment.InitialWorkItems[2].Schedule?.EpochId);

        await runtime.StartSessionAsync(new StartSessionRequest(
            "compiled_deferred_barrier_session",
            "Run deferred barrier smoke workflow.",
            [],
            [],
            module.Deployment.CreateInitialWorkItems("compiled_deferred_barrier_session")));

        var firstBatch = await runtime.RunReadyBatchAsync(
            "compiled_deferred_barrier_session",
            maxDegreeOfParallelism: 8);

        Assert.Equal(RuntimeRunStatus.ReadyBatchCompleted, firstBatch.Status);
        Assert.Equal(2, firstBatch.TurnsExecuted);
        Assert.Empty(firstBatch.Snapshot.Graph.Nodes);
        Assert.Equal(2, firstBatch.Snapshot.Artifacts.Count);
        Assert.All(
            firstBatch.Snapshot.Frames.Where(frame => frame.WorkItemKind == "BarrierLaneWork"),
            frame => Assert.Equal(FrameStatus.Deferred, frame.Status));
        Assert.Contains(firstBatch.Snapshot.Trace, trace =>
            trace.Attributes.TryGetValue("reductionMode", out var reductionMode) &&
            reductionMode == WorkItemReductionMode.DeferredToBarrier.ToString());

        var secondBatch = await runtime.RunReadyBatchAsync(
            "compiled_deferred_barrier_session",
            maxDegreeOfParallelism: 8);

        Assert.Equal(RuntimeRunStatus.NoOpenWork, secondBatch.Status);
        Assert.Equal(1, secondBatch.TurnsExecuted);
        Assert.All(secondBatch.Snapshot.WorkItems, work => Assert.Equal(WorkItemStatus.Closed, work.Status));
        var joined = secondBatch.Snapshot.Graph.ReadTyped().Of<BarrierJoinedPayload>().Latest().Payload;
        Assert.Equal(2, joined.LaneCount);
        Assert.Equal(["lane A artifact", "lane B artifact"], joined.Messages);
        Assert.Equal(["source_a", "source_b"], joined.WorkItemIds);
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

    private sealed class TempDefinitionDirectory : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"cf_scheduling_{Guid.NewGuid():N}");

        public TempDefinitionDirectory()
        {
            Directory.CreateDirectory(_path);
        }

        public string Write(string fileName, string content)
        {
            var path = Path.Combine(_path, fileName);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            if (Directory.Exists(_path))
            {
                Directory.Delete(_path, recursive: true);
            }
        }
    }
}

public sealed record BarrierLaneContext(string Goal);

public sealed class BarrierLaneFrameDefinition : CapabilityFrameDefinition<BarrierLaneContext, EchoOutput>
{
    public override string Id => "barrier.lane";
    public override string WorkItemKind => "BarrierLaneWork";
    public override ActorKind Actor => ActorKind.SmallModel;
    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability("EmitLaneArtifact")],
        [],
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskWork);
    public override OutputContract<EchoOutput> OutputContract { get; } = new(
        ArtifactKind: "BarrierLaneOutput",
        AllowedPrimitiveNames: [],
        RequiresStoredInteractionSpec: false,
        LocksSideEffectPayload: false);
    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: true,
        RequiresUserInteraction: false,
        ClosesFrameOnValidArtifact: true);

    public override BarrierLaneContext BuildContext(FrameExecutionContext context)
    {
        return new BarrierLaneContext(context.WorkItem.Goal);
    }

    public override PromptSpec BuildPrompt(BarrierLaneContext context)
    {
        return new PromptSpec("Return one lane artifact JSON object.", context.Goal);
    }

    public override ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<EchoOutput> artifact)
    {
        var batch = new ReducerBatchBuilder(context.Session.Id, context.Session.Revision);
        batch.AddNode(
            new BarrierLanePayload(context.WorkItem.Id, artifact.Output.Message),
            NodeAuthority.ModelProposed,
            NodeStatus.Accepted,
            sourceArtifactIds: [artifact.Envelope.Id]);
        batch.AddEvent(
            "BarrierLaneReduced",
            artifact.Envelope.NormalizedJson ?? artifact.Envelope.RawJson,
            sourceFrameId: context.Frame.Id,
            sourceArtifactId: artifact.Envelope.Id);
        return batch.Build();
    }
}

public sealed record BarrierJoinContext(
    string Goal,
    string? GroupId,
    string? EpochId,
    IReadOnlyList<string> WorkItemIds,
    IReadOnlyList<string> ArtifactIds,
    IReadOnlyList<string> Messages);

public sealed class BarrierJoinFrameDefinition : CapabilityFrameDefinition<BarrierJoinContext, EchoOutput>
{
    public override string Id => "barrier.join";
    public override string WorkItemKind => "BarrierJoinWork";
    public override ActorKind Actor => ActorKind.SmallModel;
    public override CapabilityManifest Manifest { get; } = new(
        [new ModelToolCapability("EmitJoinedArtifact")],
        [],
        ProviderAccessPolicy.None,
        RiskPolicy.LowRiskWork);
    public override OutputContract<EchoOutput> OutputContract { get; } = new(
        ArtifactKind: "BarrierJoinedOutput",
        AllowedPrimitiveNames: [],
        RequiresStoredInteractionSpec: false,
        LocksSideEffectPayload: false);
    public override TransitionPolicy TransitionPolicy { get; } = new(
        MayReduce: true,
        RequiresUserInteraction: false,
        ClosesFrameOnValidArtifact: true);

    public override BarrierJoinContext BuildContext(FrameExecutionContext context)
    {
        var group = context.ParallelGroup
            ?? throw new InvalidOperationException("Barrier join frame expected a parallel group context.");
        return new BarrierJoinContext(
            context.WorkItem.Goal,
            group.GroupId,
            group.EpochId,
            group.LaneResults.Select(result => result.WorkItem.Id).ToArray(),
            group.LaneResults.Select(result => result.Artifact.Id).ToArray(),
            group.LaneResults
                .Select(result => JsonSerializer.Deserialize<EchoOutput>(result.Artifact.NormalizedJson ?? result.Artifact.RawJson)?.Message ?? "")
                .ToArray());
    }

    public override PromptSpec BuildPrompt(BarrierJoinContext context)
    {
        return new PromptSpec(
            "Join the deferred lane artifacts.",
            JsonSerializer.Serialize(new
            {
                context.Goal,
                context.GroupId,
                context.EpochId,
                context.WorkItemIds,
                context.ArtifactIds,
                context.Messages
            }));
    }

    public override ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<EchoOutput> artifact)
    {
        var joinContext = JsonSerializer.Deserialize<BarrierJoinContext>(context.Frame.LocalContextJson)
            ?? throw new InvalidOperationException("Barrier join context did not deserialize.");
        var batch = new ReducerBatchBuilder(context.Session.Id, context.Session.Revision);
        batch.AddNode(
            new BarrierJoinedPayload(
                joinContext.GroupId,
                joinContext.EpochId,
                joinContext.WorkItemIds,
                joinContext.ArtifactIds,
                joinContext.Messages),
            NodeAuthority.ModelProposed,
            NodeStatus.Accepted,
            sourceArtifactIds: joinContext.ArtifactIds.Append(artifact.Envelope.Id).ToArray());
        batch.AddEvent(
            "BarrierJoined",
            artifact.Envelope.NormalizedJson ?? artifact.Envelope.RawJson,
            sourceFrameId: context.Frame.Id,
            sourceArtifactId: artifact.Envelope.Id);
        return batch.Build();
    }
}

public sealed record BarrierLanePayload(string WorkItemId, string Message) : IGraphPayload
{
    public static string Kind => "test.barrier_lane";
    public static string SchemaVersion => "v1";
}

public sealed record BarrierJoinedPayload(
    string? GroupId,
    string? EpochId,
    IReadOnlyList<string> WorkItemIds,
    IReadOnlyList<string> ArtifactIds,
    IReadOnlyList<string> Messages) : IGraphPayload
{
    public static string Kind => "test.barrier_joined";
    public static string SchemaVersion => "v1";

    public int LaneCount => WorkItemIds.Count;
}
