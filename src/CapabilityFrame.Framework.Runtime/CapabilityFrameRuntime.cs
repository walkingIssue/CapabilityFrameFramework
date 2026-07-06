using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Events;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.Validation;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Core.Flow;
using CapabilityFrame.Framework.Core.Frames;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Builder;
using CapabilityFrame.Framework.Runtime.Execution;
using CapabilityFrame.Framework.Runtime.Interactions;
using CapabilityFrame.Framework.Runtime.Stores;

namespace CapabilityFrame.Framework.Runtime;

public interface ICapabilityFrameRuntime
{
    RuntimeDescriptor Descriptor { get; }
    IFrameRegistry Frames { get; }
    IFrameFlowRegistry Flow { get; }
    IReadOnlyList<ITraceHook> TraceHooks { get; }
    IReadOnlyList<IRuntimeHook> RuntimeHooks { get; }
    IReadOnlyList<IReadModelMaterializer> ReadModelMaterializers { get; }
    IReadOnlyList<IFrameActor> Actors { get; }
    IReadOnlyList<IOutputValidator> OutputValidators { get; }
    IReadOnlyList<IInteractionSubmissionReducer> InteractionSubmissionReducers { get; }
    ValueTask<FrameworkSession> StartSessionAsync(
        StartSessionRequest request,
        CancellationToken cancellationToken = default);
    ValueTask<RuntimeTurnResult> RunUntilBlockedAsync(
        string sessionId,
        int maxTurns = 32,
        CancellationToken cancellationToken = default);
    ValueTask<RuntimeTurnResult> RunReadyBatchAsync(
        string sessionId,
        int maxDegreeOfParallelism = 4,
        CancellationToken cancellationToken = default);
    ValueTask<RuntimeTurnResult> SubmitInteractionAsync(
        SubmitInteractionRequest request,
        int maxTurns = 32,
        CancellationToken cancellationToken = default);
    ValueTask<RuntimeSnapshot> ReadSessionAsync(
        string sessionId,
        CancellationToken cancellationToken = default);
}

public sealed class CapabilityFrameRuntime : ICapabilityFrameRuntime
{
    private CapabilityFrameRuntime(
        IFrameRegistry frames,
        IFrameFlowRegistry flow,
        IReadOnlyList<ITraceHook> traceHooks,
        IReadOnlyList<IRuntimeHook> runtimeHooks,
        IReadOnlyList<IReadModelMaterializer> readModelMaterializers,
        IReadOnlyList<IFrameActor> actors,
        IReadOnlyList<IOutputValidator> outputValidators,
        IReadOnlyList<IInteractionSubmissionReducer> interactionSubmissionReducers,
        RuntimeDescriptor descriptor,
        IRuntimeStore store)
    {
        Frames = frames;
        Flow = flow;
        TraceHooks = traceHooks;
        RuntimeHooks = runtimeHooks;
        ReadModelMaterializers = readModelMaterializers;
        Actors = actors;
        OutputValidators = outputValidators;
        InteractionSubmissionReducers = interactionSubmissionReducers;
        Descriptor = descriptor;
        _store = store;
    }

    private readonly IRuntimeStore _store;

    public RuntimeDescriptor Descriptor { get; }
    public IFrameRegistry Frames { get; }
    public IFrameFlowRegistry Flow { get; }
    public IReadOnlyList<ITraceHook> TraceHooks { get; }
    public IReadOnlyList<IRuntimeHook> RuntimeHooks { get; }
    public IReadOnlyList<IReadModelMaterializer> ReadModelMaterializers { get; }
    public IReadOnlyList<IFrameActor> Actors { get; }
    public IReadOnlyList<IOutputValidator> OutputValidators { get; }
    public IReadOnlyList<IInteractionSubmissionReducer> InteractionSubmissionReducers { get; }

    public static ICapabilityFrameBuilder CreateBuilder() => new CapabilityFrameBuilder();

    internal static CapabilityFrameRuntime FromRegistrations(
        IReadOnlyList<ICapabilityFrameDefinition> frames,
        IReadOnlyList<IFrameFlowRule> flowRules,
        IReadOnlyList<ITraceHook> traceHooks,
        IReadOnlyList<IRuntimeHook> runtimeHooks,
        IReadOnlyList<IReadModelMaterializer> readModelMaterializers,
        IReadOnlyList<IFrameActor> actors,
        IReadOnlyList<IOutputValidator> outputValidators,
        IReadOnlyList<IInteractionSubmissionReducer> interactionSubmissionReducers,
        IRuntimeStore store)
    {
        var frameRegistry = new FrameRegistry();
        foreach (var frame in frames)
        {
            frameRegistry.Register(frame);
        }

        var flowRegistry = new FrameFlowRegistry();
        foreach (var rule in flowRules)
        {
            flowRegistry.Add(rule);
        }

        var descriptor = new RuntimeDescriptor(
            store.Mode,
            frames
                .Select(frame => new FrameRegistrationDescriptor(
                    frame.Id,
                    frame.WorkItemKind,
                    frame.Actor,
                    frame.UntypedOutputContract.ArtifactKind,
                    frame.GetType().FullName ?? frame.GetType().Name))
                .ToArray(),
            flowRegistry.OrderedRules
                .Select(rule => new RuntimeExtensionDescriptor(
                    rule.Id,
                    rule.GetType().FullName ?? rule.GetType().Name))
                .ToArray(),
            traceHooks
                .Select(hook => new RuntimeExtensionDescriptor(
                    hook.Id,
                    hook.GetType().FullName ?? hook.GetType().Name))
                .ToArray(),
            runtimeHooks
                .Select(hook => new RuntimeHookDescriptor(
                    hook.Id,
                    hook.GetType().FullName ?? hook.GetType().Name,
                    hook.Phases))
                .ToArray(),
            readModelMaterializers
                .Select(materializer => new RuntimeExtensionDescriptor(
                    materializer.Id,
                    materializer.GetType().FullName ?? materializer.GetType().Name))
                .ToArray(),
            actors
                .Select(actor => new RuntimeExtensionDescriptor(
                    actor.Id,
                    ImplementationType(actor)))
                .ToArray(),
            outputValidators
                .Select(validator => new RuntimeExtensionDescriptor(
                    validator.Id,
                    validator.GetType().FullName ?? validator.GetType().Name))
                .ToArray(),
            interactionSubmissionReducers
                .Select(reducer => new RuntimeExtensionDescriptor(
                    reducer.Id,
                    reducer.GetType().FullName ?? reducer.GetType().Name))
                .ToArray());

        return new CapabilityFrameRuntime(
            frameRegistry,
            flowRegistry,
            traceHooks.ToArray(),
            runtimeHooks.ToArray(),
            readModelMaterializers.ToArray(),
            actors.ToArray(),
            outputValidators.ToArray(),
            interactionSubmissionReducers.ToArray(),
            descriptor,
            store);
    }

    public ValueTask<FrameworkSession> StartSessionAsync(
        StartSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_store.Start(request));
    }

    public async ValueTask<RuntimeTurnResult> RunUntilBlockedAsync(
        string sessionId,
        int maxTurns = 32,
        CancellationToken cancellationToken = default)
    {
        if (maxTurns <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxTurns), "Max turns must be greater than zero.");
        }

        var turns = 0;
        while (turns < maxTurns)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = _store.GetState(sessionId);
            var workItem = state.NextOpenWorkItem();
            if (workItem is null)
            {
                if (state.InteractionSpecs.Any(spec => spec.Status == InteractionSpecStatus.Open))
                {
                    return new RuntimeTurnResult(
                        RuntimeRunStatus.WaitingForUser,
                        sessionId,
                        turns,
                        "Runtime is waiting for an open user interaction.",
                        state.Snapshot());
                }

                if (state.HasOpenWorkWaitingForDependencies())
                {
                    return new RuntimeTurnResult(
                        RuntimeRunStatus.WaitingForDependencies,
                        sessionId,
                        turns,
                        "Runtime is waiting for work item dependencies.",
                        state.Snapshot());
                }

                return new RuntimeTurnResult(
                    RuntimeRunStatus.NoOpenWork,
                    sessionId,
                    turns,
                    "No open work items remain.",
                    state.Snapshot());
            }

            if (!Frames.TryResolve(workItem.Kind, out var definition))
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.BlockedNoFrame,
                    sessionId,
                    turns,
                    $"No frame is registered for work item kind '{workItem.Kind}'.",
                    state.Snapshot());
            }

            var executed = await ExecuteOneAsync(state, workItem, definition, cancellationToken);
            _store.Save(state);
            turns++;
            if (executed == RuntimeRunStatus.DebugPaused)
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.DebugPaused,
                    sessionId,
                    turns,
                    "Runtime paused after a debug dump boundary.",
                    state.Snapshot());
            }

            if (executed == RuntimeRunStatus.WaitingForUser)
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.WaitingForUser,
                    sessionId,
                    turns,
                    "Runtime stopped at a user interaction boundary.",
                    state.Snapshot());
            }

            if (executed == RuntimeRunStatus.BlockedNoActor)
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.BlockedNoActor,
                    sessionId,
                    turns - 1,
                    $"No actor can handle work item '{workItem.Kind}'.",
                    state.Snapshot());
            }

            if (executed == RuntimeRunStatus.ArtifactRejected)
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.ArtifactRejected,
                    sessionId,
                    turns,
                    $"Actor output for work item '{workItem.Kind}' failed output validation.",
                    state.Snapshot());
            }
        }

        return new RuntimeTurnResult(
            RuntimeRunStatus.MaxTurnsReached,
            sessionId,
            turns,
            $"Stopped after maxTurns={maxTurns}.",
            _store.Snapshot(sessionId));
    }

    public async ValueTask<RuntimeTurnResult> RunReadyBatchAsync(
        string sessionId,
        int maxDegreeOfParallelism = 4,
        CancellationToken cancellationToken = default)
    {
        if (maxDegreeOfParallelism <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism), "Max degree of parallelism must be greater than zero.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var state = _store.GetState(sessionId);
        var readyWork = state.ReadyOpenWorkItems(maxDegreeOfParallelism);
        if (readyWork.Count == 0)
        {
            return RuntimeBlockedState(sessionId, 0, state);
        }

        foreach (var workItem in readyWork)
        {
            if (!Frames.TryResolve(workItem.Kind, out _))
            {
                return new RuntimeTurnResult(
                    RuntimeRunStatus.BlockedNoFrame,
                    sessionId,
                    0,
                    $"No frame is registered for work item kind '{workItem.Kind}'.",
                    state.Snapshot());
            }
        }

        var turns = 0;
        foreach (var selected in readyWork)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = state.WorkItems.SingleOrDefault(work =>
                string.Equals(work.Id, selected.Id, StringComparison.Ordinal));
            if (current is null ||
                current.Status != WorkItemStatus.Open ||
                !state.IsWorkItemReady(current))
            {
                continue;
            }

            var definition = Frames.Resolve(current.Kind);
            var executed = await ExecuteOneAsync(state, current, definition, cancellationToken);
            _store.Save(state);
            turns++;

            var blocking = BlockingResult(
                executed,
                sessionId,
                turns,
                current,
                state);
            if (blocking is not null)
            {
                return blocking;
            }
        }

        if (state.ReadyOpenWorkItems(1).Count > 0)
        {
            return new RuntimeTurnResult(
                RuntimeRunStatus.ReadyBatchCompleted,
                sessionId,
                turns,
                $"Executed {turns} ready work item(s); more ready work remains.",
                state.Snapshot());
        }

        return RuntimeBlockedState(sessionId, turns, state);
    }

    public ValueTask<RuntimeSnapshot> ReadSessionAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_store.Snapshot(sessionId));
    }

    public async ValueTask<RuntimeTurnResult> SubmitInteractionAsync(
        SubmitInteractionRequest request,
        int maxTurns = 32,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var state = _store.GetState(request.SessionId);
        if (request.Revision != state.Session.Revision)
        {
            throw new InvalidOperationException(
                $"Submission revision {request.Revision} does not match current revision {state.Session.Revision}.");
        }

        var interactionSpec = state.InteractionSpecs
            .SingleOrDefault(spec => string.Equals(spec.Id, request.InteractionSpecId, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Interaction spec '{request.InteractionSpecId}' was not found.");
        if (interactionSpec.Status != InteractionSpecStatus.Open)
        {
            throw new InvalidOperationException($"Interaction spec '{interactionSpec.Id}' is not open.");
        }

        var frame = state.Frames
            .Single(existing => string.Equals(existing.Id, interactionSpec.FrameId, StringComparison.Ordinal));
        var workItem = state.WorkItems
            .Single(existing => string.Equals(existing.Id, frame.WorkItemId, StringComparison.Ordinal));
        var submission = new UserSubmission(
            $"submission_{state.UserSubmissions.Count + 1}",
            state.Session.Id,
            interactionSpec.Id,
            state.Session.Revision,
            interactionSpec.SpecHash,
            request.PayloadJson,
            UserSubmissionStatus.Accepted,
            [],
            DateTimeOffset.UtcNow);
        state.UserSubmissions.Add(submission);
        ReplaceInteractionSpec(state, interactionSpec with
        {
            Status = InteractionSpecStatus.Submitted,
            ClosedAt = DateTimeOffset.UtcNow
        });

        var context = new InteractionSubmissionContext(
            state.Session,
            frame,
            workItem,
            state.Graph,
            interactionSpec,
            submission);
        var reducer = InteractionSubmissionReducers.FirstOrDefault(candidate => candidate.CanReduce(context))
            ?? throw new InvalidOperationException($"No interaction submission reducer can handle spec '{interactionSpec.Intent}'.");
        var result = await reducer.ReduceAsync(context, cancellationToken);
        ApplyReducerResult(state, result, frame, null);

        var closedWorkItem = workItem with
        {
            Status = WorkItemStatus.Closed,
            UpdatedAt = DateTimeOffset.UtcNow,
            ClosedAt = DateTimeOffset.UtcNow
        };
        state.ReplaceWorkItem(closedWorkItem);

        await AppendTraceAsync(
            state,
            new TraceRecord(
                $"trace_{state.Trace.Count + 1}",
                state.Session.Id,
                state.Session.Revision,
                new TraceSubject(TraceSubjectKind.UserSubmission, submission.Id),
                TraceAction.Submitted,
                $"User submitted interaction '{interactionSpec.Intent}'.",
                [new TraceSubject(TraceSubjectKind.InteractionSpec, interactionSpec.Id)],
                new Dictionary<string, string>
                {
                    ["reducerId"] = reducer.Id,
                    ["interactionIntent"] = interactionSpec.Intent
                },
                DateTimeOffset.UtcNow),
            frame,
            closedWorkItem,
            null,
            interactionSpec,
            submission,
            cancellationToken);

        await DispatchFlowAsync(state, frame, closedWorkItem, null, result, cancellationToken);
        await RefreshReadModelsAsync(state, cancellationToken);
        _store.Save(state);
        return await RunUntilBlockedAsync(request.SessionId, maxTurns, cancellationToken);
    }

    private static RuntimeTurnResult RuntimeBlockedState(
        string sessionId,
        int turns,
        RuntimeSessionState state)
    {
        if (state.InteractionSpecs.Any(spec => spec.Status == InteractionSpecStatus.Open))
        {
            return new RuntimeTurnResult(
                RuntimeRunStatus.WaitingForUser,
                sessionId,
                turns,
                "Runtime is waiting for an open user interaction.",
                state.Snapshot());
        }

        if (state.HasOpenWorkWaitingForDependencies())
        {
            return new RuntimeTurnResult(
                RuntimeRunStatus.WaitingForDependencies,
                sessionId,
                turns,
                "Runtime is waiting for work item dependencies.",
                state.Snapshot());
        }

        return new RuntimeTurnResult(
            RuntimeRunStatus.NoOpenWork,
            sessionId,
            turns,
            "No open work items remain.",
            state.Snapshot());
    }

    private static RuntimeTurnResult? BlockingResult(
        RuntimeRunStatus executed,
        string sessionId,
        int turns,
        WorkItem workItem,
        RuntimeSessionState state)
    {
        return executed switch
        {
            RuntimeRunStatus.DebugPaused => new RuntimeTurnResult(
                RuntimeRunStatus.DebugPaused,
                sessionId,
                turns,
                "Runtime paused after a debug dump boundary.",
                state.Snapshot()),
            RuntimeRunStatus.WaitingForUser => new RuntimeTurnResult(
                RuntimeRunStatus.WaitingForUser,
                sessionId,
                turns,
                "Runtime stopped at a user interaction boundary.",
                state.Snapshot()),
            RuntimeRunStatus.BlockedNoActor => new RuntimeTurnResult(
                RuntimeRunStatus.BlockedNoActor,
                sessionId,
                turns - 1,
                $"No actor can handle work item '{workItem.Kind}'.",
                state.Snapshot()),
            RuntimeRunStatus.ArtifactRejected => new RuntimeTurnResult(
                RuntimeRunStatus.ArtifactRejected,
                sessionId,
                turns,
                $"Actor output for work item '{workItem.Kind}' failed output validation.",
                state.Snapshot()),
            _ => null
        };
    }

    private async ValueTask<RuntimeRunStatus> ExecuteOneAsync(
        RuntimeSessionState state,
        WorkItem workItem,
        ICapabilityFrameDefinition definition,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var activeWorkItem = workItem with
        {
            Status = WorkItemStatus.InProgress,
            UpdatedAt = now
        };
        state.ReplaceWorkItem(activeWorkItem);

        var frame = new CapabilityFrameEnvelope(
            $"frame_{state.Frames.Count + 1}",
            state.Session.Id,
            state.Session.Revision,
            activeWorkItem.Id,
            activeWorkItem.Kind,
            definition.Actor,
            activeWorkItem.Goal,
            "{}",
            definition.Manifest,
            definition.UntypedOutputContract,
            definition.TransitionPolicy,
            FrameStatus.Created,
            now,
            null);
        var invoker = new FrameDefinitionInvoker(definition);
        var localContext = invoker.BuildContext(new FrameExecutionContext(
            state.Session,
            activeWorkItem,
            state.Graph,
            state.WorkItems.Where(work => work.Status == WorkItemStatus.Open).ToArray(),
            CreateParallelGroupContext(state, activeWorkItem)));
        var prompt = invoker.BuildPrompt(localContext);
        frame = frame with
        {
            LocalContextJson = JsonSerializer.Serialize(localContext),
            Status = FrameStatus.Dispatched
        };
        state.Frames.Add(frame);

        await DispatchRuntimeHooksAsync(RuntimeHookPhase.BeforeFrameDispatch, RuntimeHookAccess.ReadOnly, state, frame, activeWorkItem, null, null, null, null, cancellationToken);

        var actorContext = new FrameActorContext(
            state.Session,
            frame,
            activeWorkItem,
            state.Graph,
            localContext,
            prompt,
            definition.OutputType,
            BuildInvocationPacket(state, frame, definition, activeWorkItem, localContext, prompt));
        var actor = Actors.FirstOrDefault(candidate => candidate.CanHandle(actorContext));
        if (actor is null)
        {
            state.ReplaceWorkItem(activeWorkItem with
            {
                Status = WorkItemStatus.Blocked,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            return RuntimeRunStatus.BlockedNoActor;
        }

        var actorResult = await actor.ExecuteAsync(actorContext, cancellationToken);
        if (!definition.OutputType.IsInstanceOfType(actorResult.Output))
        {
            throw new InvalidOperationException(
                $"Actor '{actor.Id}' returned '{actorResult.Output.GetType().Name}' for frame '{definition.Id}', expected '{definition.OutputType.Name}'.");
        }

        var normalizedJson = JsonSerializer.Serialize(actorResult.Output, definition.OutputType);
        await DispatchRuntimeHooksAsync(
            RuntimeHookPhase.AfterActorOutputReceived,
            RuntimeHookAccess.ReadOnly,
            state,
            frame,
            activeWorkItem,
            null,
            null,
            null,
            null,
            cancellationToken,
            new RuntimeHookPayload(
                "actor_output",
                normalizedJson));
        var validation = await ValidateOutputAsync(
            state,
            frame,
            activeWorkItem,
            actorResult.Output,
            actorResult.RawJson ?? normalizedJson,
            normalizedJson,
            cancellationToken);
        await DispatchRuntimeHooksAsync(
            RuntimeHookPhase.AfterOutputValidation,
            RuntimeHookAccess.ReadOnly,
            state,
            frame,
            activeWorkItem,
            null,
            null,
            null,
            null,
            cancellationToken,
            new RuntimeHookPayload(
                "output_validation",
                JsonSerializer.Serialize(new
                {
                    validation.IsValid,
                    Issues = validation.Issues
                })));
        if (!validation.IsValid)
        {
            await RejectArtifactAsync(
                state,
                frame,
                activeWorkItem,
                definition,
                actor,
                actorResult,
                normalizedJson,
                validation,
                cancellationToken);
            if (state.ConsumeDebugPauseRequest())
            {
                return RuntimeRunStatus.DebugPaused;
            }

            return RuntimeRunStatus.ArtifactRejected;
        }

        var artifact = new ModelArtifact(
            $"artifact_{state.Artifacts.Count + 1}",
            state.Session.Id,
            frame.Id,
            definition.Actor,
            definition.UntypedOutputContract.ArtifactKind,
            actorResult.RawJson ?? normalizedJson,
            normalizedJson,
            ArtifactValidationStatus.Accepted,
            [],
            DateTimeOffset.UtcNow);
        state.Artifacts.Add(artifact);
        frame = frame with { Status = FrameStatus.Validated };
        ReplaceFrame(state, frame);

        await DispatchRuntimeHooksAsync(RuntimeHookPhase.AfterArtifactValidated, RuntimeHookAccess.ProposeDirectives, state, frame, activeWorkItem, artifact, null, null, null, cancellationToken);

        if (activeWorkItem.Schedule?.ReductionMode == WorkItemReductionMode.DeferredToBarrier)
        {
            var deferredFrame = frame with
            {
                Status = FrameStatus.Deferred,
                ClosedAt = DateTimeOffset.UtcNow
            };
            ReplaceFrame(state, deferredFrame);
            var deferredWorkItem = activeWorkItem with
            {
                Status = WorkItemStatus.Closed,
                UpdatedAt = DateTimeOffset.UtcNow,
                ClosedAt = DateTimeOffset.UtcNow
            };
            state.ReplaceWorkItem(deferredWorkItem);

            await AppendTraceAsync(
                state,
                new TraceRecord(
                    $"trace_{state.Trace.Count + 1}",
                    state.Session.Id,
                    state.Session.Revision,
                    new TraceSubject(TraceSubjectKind.ModelArtifact, artifact.Id),
                    TraceAction.Validated,
                    $"{definition.Id} accepted deferred lane artifact.",
                    [new TraceSubject(TraceSubjectKind.CapabilityFrame, frame.Id)],
                    MergeTraceAttributes(actorResult.TraceAttributes, WorkItemTraceAttributes(
                        definition,
                        actor,
                        activeWorkItem,
                        new Dictionary<string, string>
                        {
                            ["reductionMode"] = WorkItemReductionMode.DeferredToBarrier.ToString()
                        })),
                    DateTimeOffset.UtcNow),
                deferredFrame,
                deferredWorkItem,
                artifact,
                null,
                null,
                cancellationToken);
            await RefreshReadModelsAsync(state, cancellationToken);
            await DispatchRuntimeHooksAsync(RuntimeHookPhase.AfterTraceCommitted, RuntimeHookAccess.ReadOnly, state, deferredFrame, deferredWorkItem, artifact, null, null, null, cancellationToken);
            _store.Save(state);

            if (state.ConsumeDebugPauseRequest())
            {
                return RuntimeRunStatus.DebugPaused;
            }

            return RuntimeRunStatus.NoOpenWork;
        }

        await DispatchRuntimeHooksAsync(RuntimeHookPhase.BeforeReduction, RuntimeHookAccess.ReadOnly, state, frame, activeWorkItem, artifact, null, null, null, cancellationToken);

        var reductionContext = new FrameReductionContext(
            state.Session,
            frame,
            activeWorkItem,
            state.Graph);
        var reducerResult = invoker.Reduce(reductionContext, artifact, actorResult.Output);
        ApplyReducerResult(state, reducerResult, frame, artifact);

        frame = frame with
        {
            Status = reducerResult.InteractionSpecs.Count > 0 ? FrameStatus.InteractionPresented : FrameStatus.Reduced,
            ClosedAt = reducerResult.InteractionSpecs.Count > 0 ? null : DateTimeOffset.UtcNow
        };
        ReplaceFrame(state, frame);

        var closedWorkItem = activeWorkItem with
        {
            Status = reducerResult.InteractionSpecs.Count > 0 ? WorkItemStatus.WaitingForUser : WorkItemStatus.Closed,
            UpdatedAt = DateTimeOffset.UtcNow,
            ClosedAt = reducerResult.InteractionSpecs.Count > 0 ? null : DateTimeOffset.UtcNow
        };
        state.ReplaceWorkItem(closedWorkItem);

        await DispatchRuntimeHooksAsync(RuntimeHookPhase.AfterReduction, RuntimeHookAccess.ProposeDirectives, state, frame, closedWorkItem, artifact, null, null, null, cancellationToken);
        await AppendTraceAsync(
            state,
            new TraceRecord(
                $"trace_{state.Trace.Count + 1}",
                state.Session.Id,
                state.Session.Revision,
                new TraceSubject(TraceSubjectKind.CapabilityFrame, frame.Id),
                TraceAction.Reduced,
                $"{definition.Id} reduced actor output.",
                [new TraceSubject(TraceSubjectKind.ModelArtifact, artifact.Id)],
                MergeTraceAttributes(actorResult.TraceAttributes, WorkItemTraceAttributes(definition, actor, activeWorkItem)),
                DateTimeOffset.UtcNow),
            frame,
            closedWorkItem,
            artifact,
            null,
            null,
            cancellationToken);

        await DispatchFlowAsync(state, frame, closedWorkItem, artifact, reducerResult, cancellationToken);
        await RefreshReadModelsAsync(state, cancellationToken);
        await DispatchRuntimeHooksAsync(RuntimeHookPhase.AfterTraceCommitted, RuntimeHookAccess.ReadOnly, state, frame, closedWorkItem, artifact, null, null, null, cancellationToken);
        _store.Save(state);

        if (state.ConsumeDebugPauseRequest())
        {
            return RuntimeRunStatus.DebugPaused;
        }

        return reducerResult.InteractionSpecs.Count > 0
            ? RuntimeRunStatus.WaitingForUser
            : RuntimeRunStatus.NoOpenWork;
    }

    private static FrameInvocationPacket BuildInvocationPacket(
        RuntimeSessionState state,
        CapabilityFrameEnvelope frame,
        ICapabilityFrameDefinition definition,
        WorkItem workItem,
        object localContext,
        PromptSpec prompt)
    {
        var sliceSpec = definition is IGraphSliceFrameDefinition sliceDefinition
            ? sliceDefinition.GraphSlice
            : GraphSliceSpec.All;
        var graphSlice = ApplyGraphSlice(state.Graph, sliceSpec);
        var activeConstraints = graphSlice.Nodes
            .Where(node => node.Kind.Contains("constraint", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return new FrameInvocationPacket(
            frame.Id,
            definition.Id,
            workItem.Id,
            workItem.Kind,
            frame.ActiveActor,
            frame.Manifest,
            frame.OutputContract,
            sliceSpec,
            graphSlice,
            sliceSpec.IncludeOpenWorkItems
                ? state.WorkItems.Where(item => item.Status == WorkItemStatus.Open).ToArray()
                : [],
            activeConstraints,
            JsonSerializer.Serialize(localContext, localContext.GetType()),
            prompt);
    }

    private static GraphSnapshot ApplyGraphSlice(GraphSnapshot graph, GraphSliceSpec spec)
    {
        var nodes = graph.Nodes
            .Where(node => spec.NodeKinds.Count == 0 || spec.NodeKinds.Contains(node.Kind, StringComparer.Ordinal))
            .Where(node => spec.NodeStatuses.Count == 0 || spec.NodeStatuses.Contains(node.Status))
            .ToArray();
        var nodeIds = nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var edges = graph.Edges
            .Where(edge => spec.EdgeKinds.Count == 0 || spec.EdgeKinds.Contains(edge.Kind, StringComparer.Ordinal))
            .Where(edge => nodeIds.Contains(edge.FromNodeId) && nodeIds.Contains(edge.ToNodeId))
            .ToArray();
        return new GraphSnapshot(graph.SessionId, graph.Revision, nodes, edges);
    }

    private static ParallelGroupContext? CreateParallelGroupContext(
        RuntimeSessionState state,
        WorkItem workItem)
    {
        var schedule = workItem.Schedule;
        var dependencyIds = schedule?.DependsOnWorkItemIds ?? [];
        if (dependencyIds.Count == 0)
        {
            return null;
        }

        var laneResults = new List<ParallelLaneResult>();
        foreach (var dependencyId in dependencyIds)
        {
            var laneWorkItem = state.WorkItems.SingleOrDefault(candidate =>
                string.Equals(candidate.Id, dependencyId, StringComparison.Ordinal));
            if (laneWorkItem is null)
            {
                continue;
            }

            var laneFrame = state.Frames
                .Where(frame => string.Equals(frame.WorkItemId, laneWorkItem.Id, StringComparison.Ordinal))
                .OrderByDescending(frame => frame.CreatedAt)
                .FirstOrDefault();
            if (laneFrame is null)
            {
                continue;
            }

            var laneArtifact = state.Artifacts
                .Where(artifact =>
                    string.Equals(artifact.FrameId, laneFrame.Id, StringComparison.Ordinal) &&
                    artifact.ValidationStatus == ArtifactValidationStatus.Accepted)
                .OrderByDescending(artifact => artifact.CreatedAt)
                .FirstOrDefault();
            if (laneArtifact is null)
            {
                continue;
            }

            laneResults.Add(new ParallelLaneResult(
                laneWorkItem,
                laneFrame,
                laneArtifact,
                laneWorkItem.Schedule?.LaneId,
                laneWorkItem.Schedule?.ParentWorkItemId));
        }

        return laneResults.Count == 0
            ? null
            : new ParallelGroupContext(
                schedule?.GroupId,
                schedule?.EpochId,
                schedule?.JoinPolicy ?? WorkItemJoinPolicy.All,
                schedule?.DependencyQuorum,
                laneResults);
    }

    private async ValueTask<OutputValidationResult> ValidateOutputAsync(
        RuntimeSessionState state,
        CapabilityFrameEnvelope frame,
        WorkItem workItem,
        object output,
        string rawJson,
        string normalizedJson,
        CancellationToken cancellationToken)
    {
        var applicableValidators = OutputValidators
            .Where(validator => validator.OutputType.IsAssignableFrom(output.GetType()))
            .ToArray();
        if (applicableValidators.Length == 0)
        {
            return OutputValidationResult.Valid;
        }

        var issues = new List<OutputValidationIssue>();
        var context = new OutputValidationContext(
            state.Session,
            frame,
            workItem,
            state.Graph,
            frame.OutputContract,
            output,
            rawJson,
            normalizedJson);
        foreach (var validator in applicableValidators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            issues.AddRange(result.Issues);
        }

        return issues.Count == 0
            ? OutputValidationResult.Valid
            : new OutputValidationResult(issues);
    }

    private async ValueTask RejectArtifactAsync(
        RuntimeSessionState state,
        CapabilityFrameEnvelope frame,
        WorkItem activeWorkItem,
        ICapabilityFrameDefinition definition,
        IFrameActor actor,
        FrameActorResult actorResult,
        string normalizedJson,
        OutputValidationResult validation,
        CancellationToken cancellationToken)
    {
        var errors = validation.Issues
            .Where(issue => issue.Severity == OutputValidationSeverity.Error)
            .Select(FormatValidationIssue)
            .ToArray();
        var artifact = new ModelArtifact(
            $"artifact_{state.Artifacts.Count + 1}",
            state.Session.Id,
            frame.Id,
            definition.Actor,
            definition.UntypedOutputContract.ArtifactKind,
            actorResult.RawJson ?? normalizedJson,
            normalizedJson,
            ArtifactValidationStatus.Rejected,
            errors,
            DateTimeOffset.UtcNow);
        state.Artifacts.Add(artifact);

        var rejectedFrame = frame with
        {
            Status = FrameStatus.Rejected,
            ClosedAt = DateTimeOffset.UtcNow
        };
        ReplaceFrame(state, rejectedFrame);
        var blockedWorkItem = activeWorkItem with
        {
            Status = WorkItemStatus.Blocked,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        state.ReplaceWorkItem(blockedWorkItem);

        await AppendTraceAsync(
            state,
            new TraceRecord(
                $"trace_{state.Trace.Count + 1}",
                state.Session.Id,
                state.Session.Revision,
                new TraceSubject(TraceSubjectKind.ModelArtifact, artifact.Id),
                TraceAction.Rejected,
                $"{definition.Id} output failed validation.",
                [new TraceSubject(TraceSubjectKind.CapabilityFrame, frame.Id)],
                MergeTraceAttributes(actorResult.TraceAttributes, new Dictionary<string, string>
                {
                    ["actor"] = definition.Actor.ToString(),
                    ["actorId"] = actor.Id,
                    ["workItemKind"] = activeWorkItem.Kind,
                    ["validationErrorCount"] = errors.Length.ToString()
                }),
                DateTimeOffset.UtcNow),
            rejectedFrame,
            blockedWorkItem,
            artifact,
            null,
            null,
            cancellationToken);
        await RefreshReadModelsAsync(state, cancellationToken);
    }

    private static string FormatValidationIssue(OutputValidationIssue issue)
    {
        return string.IsNullOrWhiteSpace(issue.Path)
            ? $"{issue.Code}: {issue.Message}"
            : $"{issue.Code} at {issue.Path}: {issue.Message}";
    }

    private async ValueTask DispatchFlowAsync(
        RuntimeSessionState state,
        CapabilityFrameEnvelope frame,
        WorkItem workItem,
        ModelArtifact? artifact,
        ReducerResult reducerResult,
        CancellationToken cancellationToken)
    {
        await DispatchRuntimeHooksAsync(RuntimeHookPhase.BeforeFlow, RuntimeHookAccess.ProposeDirectives, state, frame, workItem, artifact, null, null, null, cancellationToken);

        var flowContext = new FrameFlowContext(
            state.Session,
            frame,
            workItem,
            state.Graph,
            artifact,
            state.WorkItems.Where(item => item.Status == WorkItemStatus.Open).ToArray(),
            reducerResult.FlowIntents
                .Select(intent => new FrameFlowIntentView(
                    intent.Intent,
                    intent.SourceNodeId,
                    intent.Rationale,
                    intent.Properties))
                .ToArray());

        var decisions = new List<FrameFlowDecision>();
        foreach (var rule in Flow.OrderedRules.Where(rule => rule.Applies(flowContext)))
        {
            var decision = rule.Evaluate(flowContext);
            decisions.Add(decision);
            foreach (var item in decision.WorkItemsToAdd)
            {
                state.WorkItems.Add(item);
            }

            await AppendTraceAsync(
                state,
                new TraceRecord(
                    $"trace_{state.Trace.Count + 1}",
                    state.Session.Id,
                    state.Session.Revision,
                    new TraceSubject(TraceSubjectKind.WorkItem, workItem.Id),
                    TraceAction.Routed,
                    decision.Rationale,
                    [new TraceSubject(TraceSubjectKind.CapabilityFrame, frame.Id)],
                    new Dictionary<string, string>
                    {
                        ["ruleId"] = decision.RuleId,
                        ["decision"] = decision.Kind.ToString()
                    },
                    DateTimeOffset.UtcNow),
                frame,
                workItem,
                artifact,
                null,
                null,
                cancellationToken);
        }

        await DispatchRuntimeHooksAsync(
            RuntimeHookPhase.AfterFlow,
            RuntimeHookAccess.ReadOnly,
            state,
            frame,
            workItem,
            artifact,
            null,
            null,
            null,
            cancellationToken,
            new RuntimeHookPayload(
                "flow_result",
                JsonSerializer.Serialize(new
                {
                    FlowContext = flowContext,
                    Decisions = decisions
                })));
    }

    private void ApplyReducerResult(
        RuntimeSessionState state,
        ReducerResult result,
        CapabilityFrameEnvelope frame,
        ModelArtifact? artifact)
    {
        foreach (var mutation in result.GraphMutations)
        {
            switch (mutation)
            {
                case AddGraphNode add:
                    state.Nodes.Add(add.Node);
                    break;
                case UpdateGraphNode update:
                    ReplaceNode(state, update.Node);
                    break;
                case AddGraphEdge add:
                    state.Edges.Add(add.Edge);
                    break;
            }
        }

        foreach (var mutation in result.WorkItemMutations)
        {
            switch (mutation)
            {
                case AddWorkItem add:
                    state.WorkItems.Add(add.WorkItem);
                    break;
                case UpdateWorkItem update:
                    state.ReplaceWorkItem(update.WorkItem);
                    break;
            }
        }

        foreach (var draft in result.InteractionSpecs)
        {
            state.InteractionSpecs.Add(new InteractionSpec(
                $"interaction_{state.InteractionSpecs.Count + 1}",
                state.Session.Id,
                frame.Id,
                state.Session.Revision,
                draft.Intent,
                draft.Components,
                draft.SubmissionSchemaJson,
                $"spec_hash_{state.InteractionSpecs.Count + 1}",
                InteractionSpecStatus.Open,
                DateTimeOffset.UtcNow,
                null));
        }

        foreach (var draft in result.Events)
        {
            var eventDraft = draft with
            {
                SourceFrameId = draft.SourceFrameId ?? frame.Id,
                SourceArtifactId = draft.SourceArtifactId ?? artifact?.Id
            };
            state.AddEvent(eventDraft);
        }
    }

    private async ValueTask DispatchRuntimeHooksAsync(
        RuntimeHookPhase phase,
        RuntimeHookAccess access,
        RuntimeSessionState state,
        CapabilityFrameEnvelope? frame,
        WorkItem? workItem,
        ModelArtifact? artifact,
        InteractionSpec? interactionSpec,
        UserSubmission? submission,
        StateEvent? stateEvent,
        CancellationToken cancellationToken,
        RuntimeHookPayload? payload = null)
    {
        foreach (var hook in RuntimeHooks.Where(hook => hook.Phases.Contains(phase)))
        {
            var result = await hook.HandleAsync(new RuntimeHookContext(
                phase,
                access,
                state.Session,
                state.Graph,
                workItem,
                frame,
                artifact,
                interactionSpec,
                submission,
                stateEvent,
                state.Trace.ToArray(),
                payload), cancellationToken);
            state.ReadModelPatches.AddRange(result.ReadModelPatches);
            if (result.PauseRuntime)
            {
                state.RequestDebugPause();
            }
        }
    }

    private async ValueTask RefreshReadModelsAsync(
        RuntimeSessionState state,
        CancellationToken cancellationToken)
    {
        foreach (var materializer in ReadModelMaterializers)
        {
            var patches = await materializer.MaterializeAsync(new ReadModelMaterializationContext(
                state.Session,
                state.Graph,
                state.WorkItems.Where(work => work.Status == WorkItemStatus.Open).ToArray(),
                state.Trace.ToArray()), cancellationToken);
            state.ReadModelPatches.AddRange(patches);
        }
    }

    private async ValueTask AppendTraceAsync(
        RuntimeSessionState state,
        TraceRecord record,
        CapabilityFrameEnvelope? frame,
        WorkItem? workItem,
        ModelArtifact? artifact,
        InteractionSpec? interactionSpec,
        UserSubmission? submission,
        CancellationToken cancellationToken)
    {
        state.Trace.Add(record);
        foreach (var hook in TraceHooks)
        {
            await hook.OnTraceAsync(new TraceHookContext(
                state.Session,
                record,
                frame,
                workItem,
                artifact,
                interactionSpec,
                submission,
                null,
                state.Graph), cancellationToken);
        }
    }

    private static IReadOnlyDictionary<string, string> MergeTraceAttributes(
        IReadOnlyDictionary<string, string>? actorAttributes,
        IReadOnlyDictionary<string, string> runtimeAttributes)
    {
        var merged = new Dictionary<string, string>(runtimeAttributes, StringComparer.Ordinal);
        if (actorAttributes is not null)
        {
            foreach (var pair in actorAttributes)
            {
                merged[pair.Key] = pair.Value;
            }
        }

        return merged;
    }

    private static IReadOnlyDictionary<string, string> WorkItemTraceAttributes(
        ICapabilityFrameDefinition definition,
        IFrameActor actor,
        WorkItem workItem,
        IReadOnlyDictionary<string, string>? additional = null)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["actor"] = definition.Actor.ToString(),
            ["actorId"] = actor.Id,
            ["workItemKind"] = workItem.Kind
        };
        var schedule = workItem.Schedule;
        if (schedule is not null)
        {
            AddIfPresent(attributes, "groupId", schedule.GroupId);
            AddIfPresent(attributes, "epochId", schedule.EpochId);
            AddIfPresent(attributes, "laneId", schedule.LaneId);
            AddIfPresent(attributes, "parentWorkItemId", schedule.ParentWorkItemId);
            attributes["executionKind"] = schedule.ExecutionKind.ToString();
            attributes["joinPolicy"] = schedule.JoinPolicy.ToString();
            attributes["reductionMode"] = schedule.ReductionMode.ToString();
        }

        if (additional is not null)
        {
            foreach (var pair in additional)
            {
                attributes[pair.Key] = pair.Value;
            }
        }

        return attributes;
    }

    private static void AddIfPresent(
        Dictionary<string, string> attributes,
        string key,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            attributes[key] = value;
        }
    }

    private static string ImplementationType(IFrameActor actor)
    {
        return actor is IFrameActorDescriptorOverride descriptor
            ? descriptor.ImplementationType
            : actor.GetType().FullName ?? actor.GetType().Name;
    }

    private static void ReplaceFrame(
        RuntimeSessionState state,
        CapabilityFrameEnvelope frame)
    {
        var index = state.Frames.FindIndex(existing => string.Equals(existing.Id, frame.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            state.Frames[index] = frame;
        }
    }

    private static void ReplaceInteractionSpec(
        RuntimeSessionState state,
        InteractionSpec interactionSpec)
    {
        var index = state.InteractionSpecs.FindIndex(existing => string.Equals(existing.Id, interactionSpec.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            state.InteractionSpecs[index] = interactionSpec;
        }
    }

    private static void ReplaceNode(
        RuntimeSessionState state,
        GraphNode node)
    {
        var index = state.Nodes.FindIndex(existing => string.Equals(existing.Id, node.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            state.Nodes[index] = node;
        }
    }
}

public sealed record RuntimeDescriptor(
    RuntimeStoreMode StoreMode,
    IReadOnlyList<FrameRegistrationDescriptor> Frames,
    IReadOnlyList<RuntimeExtensionDescriptor> FlowRules,
    IReadOnlyList<RuntimeExtensionDescriptor> TraceHooks,
    IReadOnlyList<RuntimeHookDescriptor> RuntimeHooks,
    IReadOnlyList<RuntimeExtensionDescriptor> ReadModelMaterializers,
    IReadOnlyList<RuntimeExtensionDescriptor> Actors,
    IReadOnlyList<RuntimeExtensionDescriptor> OutputValidators,
    IReadOnlyList<RuntimeExtensionDescriptor> InteractionSubmissionReducers);

public sealed record FrameRegistrationDescriptor(
    string FrameId,
    string WorkItemKind,
    ActorKind Actor,
    string ArtifactKind,
    string ImplementationType);

public sealed record RuntimeExtensionDescriptor(
    string Id,
    string ImplementationType);

public sealed record RuntimeHookDescriptor(
    string Id,
    string ImplementationType,
    IReadOnlyList<RuntimeHookPhase> Phases);

public enum RuntimeStoreMode
{
    InMemory,
    FileSystem,
    SqlServer
}
