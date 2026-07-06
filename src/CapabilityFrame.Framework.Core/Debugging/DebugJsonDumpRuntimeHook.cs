using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;

namespace CapabilityFrame.Framework.Core.Debugging;

public class DebugJsonDumpRuntimeHook : IRuntimeHook
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public DebugJsonDumpRuntimeHook(string id = "debug_json_dump")
    {
        Id = string.IsNullOrWhiteSpace(id)
            ? throw new ArgumentException("Debug hook id is required.", nameof(id))
            : id;
    }

    public string Id { get; }

    public IReadOnlyList<RuntimeHookPhase> Phases { get; } =
    [
        RuntimeHookPhase.BeforeFrameDispatch,
        RuntimeHookPhase.AfterActorOutputReceived,
        RuntimeHookPhase.AfterOutputValidation,
        RuntimeHookPhase.AfterArtifactValidated,
        RuntimeHookPhase.BeforeReduction,
        RuntimeHookPhase.AfterReduction,
        RuntimeHookPhase.BeforeFlow,
        RuntimeHookPhase.AfterFlow,
        RuntimeHookPhase.AfterTraceCommitted
    ];

    public ValueTask<RuntimeHookResult> HandleAsync(
        RuntimeHookContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var payload = new
        {
            dumpId = $"{context.Session.Id}:{context.Session.Revision}:{context.Phase}:{context.Frame?.Id ?? "session"}",
            phase = context.Phase.ToString(),
            access = context.Access.ToString(),
            session = context.Session,
            workItem = context.WorkItem,
            frame = context.Frame,
            artifact = context.Artifact,
            interactionSpec = context.InteractionSpec,
            submission = context.Submission,
            stateEvent = context.StateEvent,
            graph = context.Graph,
            trace = context.Trace,
            boundaryPayload = context.Payload
        };
        var causes = Causes(context);
        return ValueTask.FromResult(new RuntimeHookResult(
            [],
            [
                new ReadModelPatch(
                    new ReadModelKey("debug.json_dumps", context.Session.Id),
                    "append",
                    JsonSerializer.Serialize(payload, JsonOptions),
                    causes)
            ],
            PauseRuntime: true));
    }

    private static IReadOnlyList<TraceSubject> Causes(RuntimeHookContext context)
    {
        var causes = new List<TraceSubject>
        {
            new(TraceSubjectKind.Session, context.Session.Id)
        };
        if (context.WorkItem is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.WorkItem, context.WorkItem.Id));
        }

        if (context.Frame is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.CapabilityFrame, context.Frame.Id));
        }

        if (context.Artifact is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.ModelArtifact, context.Artifact.Id));
        }

        if (context.InteractionSpec is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.InteractionSpec, context.InteractionSpec.Id));
        }

        if (context.Submission is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.UserSubmission, context.Submission.Id));
        }

        if (context.StateEvent is not null)
        {
            causes.Add(new TraceSubject(TraceSubjectKind.StateEvent, context.StateEvent.Id));
        }

        return causes;
    }
}
