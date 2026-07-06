using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Execution;
using Coding.Agent.Workflow.Debug.Hooks;
using Generated.CodingAgent.Frames;
using Generated.CodingAgent.Frames.Debug;

namespace CapabilityFrame.Framework.CodingAgentWorkflowSmoke;

public sealed class CodingAgentWorkflowSmokeTests
{
    [Fact]
    public async Task StaticCodingAgentWorkflow_RunsGeneratedFrameToUserBoundary()
    {
        var actor = new CodingAgentScriptedActor();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new CodingIntakeFrame())
            .AddActor(actor)
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "coding_agent_static_smoke",
            "Add a compiler smoke test without changing runtime semantics.",
            [],
            [],
            [
                new WorkItem(
                    "work_coding_intake",
                    "coding_agent_static_smoke",
                    "coding.intake",
                    WorkItemStatus.Open,
                    "Design the first implementation direction for a coding agent workflow.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var result = await runtime.RunUntilBlockedAsync("coding_agent_static_smoke");

        Assert.Equal(RuntimeRunStatus.WaitingForUser, result.Status);
        Assert.Equal(1, result.TurnsExecuted);
        Assert.Contains("[PromptLayer:L5Kernel]", actor.ObservedSystemPrompt);
        Assert.Contains("[PromptLayer:L1Capabilities]", actor.ObservedSystemPrompt);
        Assert.Contains("Current user request: Design the first implementation direction", actor.ObservedUserPrompt);
        Assert.Equal("CodingDirectionInteraction", Assert.Single(result.Snapshot.Artifacts).Kind);

        var interaction = Assert.Single(result.Snapshot.InteractionSpecs);
        Assert.Equal("choose_coding_direction", interaction.Intent);
        Assert.Equal("CodingTaskDirectionCards", Assert.Single(interaction.Components).PrimitiveName);
        Assert.Equal(WorkItemStatus.WaitingForUser, Assert.Single(result.Snapshot.WorkItems).Status);
    }

    [Fact]
    public async Task StaticCodingAgentDebugWorkflow_RunsGeneratedDebugFrameToUserBoundary()
    {
        var actor = new CodingAgentScriptedActor();
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddFrame(new CodingIntakeFrameDebug())
            .AddRuntimeHook(new CodingAgentWorkflowDebugJsonDumpHook())
            .AddActor(actor)
            .Build();

        await runtime.StartSessionAsync(new StartSessionRequest(
            "coding_agent_debug_static_smoke",
            "Add a compiler smoke test without changing runtime semantics.",
            [],
            [],
            [
                new WorkItem(
                    "work_coding_intake_debug",
                    "coding_agent_debug_static_smoke",
                    "coding.intake",
                    WorkItemStatus.Open,
                    "Design the first implementation direction for a coding agent workflow.",
                    1,
                    [],
                    null,
                    null,
                    DateTimeOffset.UtcNow,
                    null,
                    null)
            ]));

        var paused = await runtime.RunUntilBlockedAsync("coding_agent_debug_static_smoke");

        Assert.Equal(RuntimeRunStatus.DebugPaused, paused.Status);
        Assert.DoesNotContain("[PromptLayer:L6DebugWorkflow]", actor.ObservedSystemPrompt);
        Assert.Equal("coding.intake.debug", actor.ObservedFrameDefinitionId);
        Assert.Equal("CodingTaskDirectionCards", Assert.Single(Assert.Single(paused.Snapshot.InteractionSpecs).Components).PrimitiveName);
        Assert.Contains(paused.Snapshot.ReadModelPatches, patch =>
            patch.Key.Name == "debug.json_dumps" &&
            patch.Operation == "append" &&
            patch.PayloadJson.Contains("\"phase\": \"BeforeFrameDispatch\"", StringComparison.Ordinal));
        Assert.Contains(paused.Snapshot.ReadModelPatches, patch =>
            patch.Key.Name == "debug.json_dumps" &&
            patch.PayloadJson.Contains("\"phase\": \"AfterActorOutputReceived\"", StringComparison.Ordinal) &&
            patch.PayloadJson.Contains("\"kind\": \"actor_output\"", StringComparison.Ordinal));
        Assert.Contains(paused.Snapshot.ReadModelPatches, patch =>
            patch.Key.Name == "debug.json_dumps" &&
            patch.PayloadJson.Contains("\"phase\": \"AfterFlow\"", StringComparison.Ordinal) &&
            patch.PayloadJson.Contains("\"kind\": \"flow_result\"", StringComparison.Ordinal));

        var continued = await runtime.RunUntilBlockedAsync("coding_agent_debug_static_smoke");

        Assert.Equal(RuntimeRunStatus.WaitingForUser, continued.Status);
        Assert.Equal(WorkItemStatus.WaitingForUser, Assert.Single(continued.Snapshot.WorkItems).Status);
    }

    private sealed class CodingAgentScriptedActor : IFrameActor
    {
        public string Id => "coding_agent_scripted_actor";
        public string ObservedSystemPrompt { get; private set; } = "";
        public string ObservedUserPrompt { get; private set; } = "";
        public string ObservedFrameDefinitionId { get; private set; } = "";

        public bool CanHandle(FrameActorContext context)
        {
            return context.Frame.ActiveActor == ActorKind.SmallModel &&
                context.OutputType == typeof(InteractionSpecOutput) &&
                string.Equals(context.WorkItem.Kind, "coding.intake", StringComparison.Ordinal);
        }

        public ValueTask<FrameActorResult> ExecuteAsync(
            FrameActorContext context,
            CancellationToken cancellationToken = default)
        {
            ObservedSystemPrompt = context.Prompt.SystemInstructions;
            ObservedUserPrompt = context.Prompt.UserPrompt;
            ObservedFrameDefinitionId = context.InvocationPacket.FrameDefinitionId;

            var output = new InteractionSpecOutput(
                "choose_coding_direction",
                [
                    new InteractionComponentOutput(
                        "direction_cards",
                        "CodingTaskDirectionCards",
                        """
                        {
                          "options": [
                            {
                              "id": "narrow_compiler_slice",
                              "label": "Narrow compiler slice",
                              "description": "Implement the smallest prompt-stack compiler change and verify it statically."
                            }
                          ]
                        }
                        """)
                ]);
            return ValueTask.FromResult(new FrameActorResult(
                output,
                TraceAttributes: new Dictionary<string, string>
                {
                    ["smoke"] = "static_coding_agent_workflow"
                }));
        }
    }
}
