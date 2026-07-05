# Capability Frame Framework Design

This framework is a traceability and authority kernel for model-mediated work.
Planning is one possible domain effect, not the framework's core effect.

## Cognitive Policy

This extraction uses **Abstraction Fitness With Migration Proof**.

Before creating a framework abstraction, ask:

1. What abstraction is this really?
   Kernel primitive, frame definition, flow rule, graph payload, reducer, trace hook, read model materializer, provider adapter, domain pack, or UI concern.
2. What migration proves it is real?
   The abstraction must absorb one existing behavior from the current harness.
3. What must remain domain-neutral?
   The kernel may know about frames, graph state, contracts, flow, evidence, trace, interactions, reducers, hooks, and read models. It must not know about a product domain except through domain packs.
4. What is the smallest reversible move?
   Each migration should keep the old harness behavior testable and avoid a big-bang rewrite.
5. What is the author experience?
   If adding a new model capability still requires editing a large runtime switch, the extraction failed.

Committed frame: this is a framework/kernel extraction for traceable model-mediated work, not a product-domain refactor and not a speculative rewrite.

## Codebase Reading Summary

The current harness already contains useful framework-grade envelopes:

- `CapabilityFrame`, `CapabilityManifest`, `OutputContract`, `TransitionPolicy`
- `GraphNode`, `GraphEdge`, `WorkItem`
- `ModelArtifact`, `InteractionSpec`, `UserSubmission`, `StateEvent`
- provider contracts such as `IInferenceProvider`
- a validation layer for artifacts, interaction specs, and submissions

The pressure points are concentrated in `HarnessRuntime`:

- frame construction is hardcoded per work item,
- prompts live as static methods in the runtime,
- local context builders live in the runtime,
- artifact reducers live in the runtime,
- frame flow and readiness guards live inside specific reducers,
- typed graph payloads are mostly ad hoc JSON parsing,
- read model materialization mixes generic concepts with demo-domain aliases,
- validation is centralized rather than contract-specific.

The current shape proves one product loop, but it is not yet an authorable framework.

## Design Goals

The framework should let an application author define:

- graph payload types,
- model output contract types,
- capability frame definitions,
- local context builders,
- reducers,
- frame flow rules,
- trace hooks,
- read model materializers,
- provider/tool capabilities,
- interaction primitive contracts.

The runtime should provide:

- session and revision management,
- agenda selection,
- frame execution,
- model dispatch,
- raw and normalized artifact persistence,
- output validation,
- stored interaction specs,
- submission parsing,
- reducer batch application,
- trace and evidence plumbing,
- frame flow routing,
- hook dispatch,
- read model refresh.

## Non-Goals For The First Extraction

- No complete rewrite of the current working harness.
- No persistence schema design beyond preserving JSON envelopes.
- No full authority-policy DSL yet.
- No real package publishing.
- No product-domain-specific framework kernel types.
- No attempt to make every existing node strongly typed immediately.

## Implementation Checkpoint

The current framework implementation has moved past pure composition. It now
has an in-memory runtime loop that can start sessions, execute serial work
items through registered frame definitions and actors, dispatch provider-backed
model frames through `IInferenceProvider`, validate outputs before reduction,
persist artifacts, apply reducer batches, dispatch flow rules, emit trace records,
refresh read models, stop for stored interaction specs, accept durable user
submissions, reduce those submissions, and resume execution.

This is still not the production-complete kernel. The important missing pieces
are concrete provider clients, primitive and submission validator
decomposition, validated runtime hook directive application, persistence stores
beyond memory, and richer reader/query APIs.

## Layered Architecture

```text
CapabilityFrame.Framework.Abstractions
  Domain-neutral contracts and small types.

CapabilityFrame.Framework.Core
  Typed graph payload registry, frame registry, contract registry,
  reducer batches, frame flow router, trace contracts, and validation hooks.

CapabilityFrame.Framework.Runtime
  Session runtime, agenda loop, model dispatch, artifact persistence,
  interaction storage, state event application, trace hook dispatch,
  read model refresh, and DI-friendly runtime composition.

CapabilityFrame.Framework.Testing
  Fake inference providers, scripted frame outputs, in-memory stores,
  golden trace assertions.

Domain packs
  Optional packages that register graph payloads, frame definitions,
  flow rules, validators, trace hooks, read model materializers, and provider tools.

Applications
  Compose the framework, domain packs, providers, storage, API, and UI.
```

## Framework Effect

The framework does not promise that the model will plan, book, diagnose, draft,
or optimize. It promises that model-mediated work happens inside explicit
frames, produces validated artifacts, asks users through stored interaction
specs, reduces state through harness-owned code, and leaves a retrievable trace.

Application value comes from the domain pack and product code layered on top of
that kernel. The same core should support travel planning, research workflows,
document drafting, software delivery, classroom tutoring, or any other domain
where the product needs auditable interaction between user, model, harness, and
external providers.

## Core Concepts

### Durable Envelopes

The framework stores durable JSON payloads inside rigid envelopes.

```csharp
public sealed record GraphNode(
    string Id,
    string SessionId,
    string Kind,
    string SchemaVersion,
    string PayloadJson,
    NodeAuthority Authority,
    NodeStatus Status,
    IReadOnlyList<string> SourceArtifactIds,
    IReadOnlyList<string> SourceSubmissionIds,
    IReadOnlyList<string> EvidenceRecordIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);
```

The envelope remains JSON-friendly and persistence-friendly. Application authors work through typed helpers.

### Typed Graph Payloads

```csharp
public interface IGraphPayload
{
    static abstract string Kind { get; }
    static abstract string SchemaVersion { get; }
}

public sealed record TypedNode<TPayload>(
    string Id,
    TPayload Payload,
    NodeAuthority Authority,
    NodeStatus Status)
    where TPayload : IGraphPayload;
```

Graph queries should look like:

```csharp
var timeWindow = context.Graph
    .Of<TimeWindowPayload>()
    .Accepted()
    .LatestOrDefault();
```

Reducers should write:

```csharp
batch.AddNode(
    new TimeWindowPayload(start, end),
    authority: NodeAuthority.UserConfirmed,
    status: NodeStatus.Accepted);
```

### Typed Frame Outputs

```csharp
public interface IFrameOutput
{
    static abstract string ContractVersion { get; }
}

public sealed record ValidatedArtifact<TOutput>(
    ModelArtifact Envelope,
    TOutput Output)
    where TOutput : IFrameOutput;
```

The runtime stores raw model JSON and normalized JSON. Frame reducers receive typed output only after validation.

### Capability Frame Definitions

```csharp
public abstract class CapabilityFrameDefinition<TContext, TOutput>
    where TOutput : IFrameOutput
{
    public abstract string Id { get; }
    public abstract string WorkItemKind { get; }
    public abstract ActorKind Actor { get; }
    public abstract CapabilityManifest Manifest { get; }
    public abstract OutputContract<TOutput> OutputContract { get; }
    public abstract TransitionPolicy TransitionPolicy { get; }

    public abstract TContext BuildContext(FrameExecutionContext context);
    public abstract PromptSpec BuildPrompt(TContext context);

    public abstract ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<TOutput> artifact);
}
```

This is the central authoring unit. Adding a model capability should mean registering a frame definition, not editing the runtime.

### Interaction Frames

Interaction-spec-producing frames are still model frames, but their output type is an interaction proposal.

```csharp
public sealed record InteractionSpecOutput(
    string Intent,
    IReadOnlyList<InteractionComponentSpec> Components)
    : IFrameOutput
{
    public static string ContractVersion => "interaction-spec.v1";
}
```

The runtime validates the proposal, stores an `InteractionSpec`, and stops until the user submits.

### Reducer Batches

Reducers do not mutate state directly. They return a batch.

```csharp
public sealed record ReducerResult(
    IReadOnlyList<StateEventDraft> Events,
    IReadOnlyList<GraphMutation> GraphMutations,
    IReadOnlyList<InteractionSpecDraft> InteractionSpecs,
    IReadOnlyList<WorkItemMutation> WorkItemMutations,
    IReadOnlyList<FrameFlowIntent> FlowIntents);
```

The runtime applies the batch atomically and appends trace.

### Frame Flow Router

Model output may recommend a transition. It cannot choose the next frame directly.

```csharp
public interface IFrameFlowRule
{
    string Id { get; }
    int Priority { get; }

    bool Applies(FrameFlowContext context);
    FrameFlowDecision Evaluate(FrameFlowContext context);
}
```

Examples:

- `MissingFactBeforeContinuationRule`
- `ConcreteContinuityBeforeCommitmentRule`
- `FollowUpResearchTaskRule`
- `SideEffectRequiresCompleteTermsRule`
- `UserConfirmationBoundaryRule`
- `LoopGuardRule`

Frame flow order:

```text
Frame artifact validated
-> frame reducer returns semantic state and transition intent
-> reducer batch is applied
-> frame flow router evaluates current graph, artifact, work item, and intent
-> router opens/blocks/supersedes work items
-> agenda selector chooses the next work item
```

### Continuity As A Kernel Concept

The framework should keep the generic concept of continuity:

```csharp
public sealed record ContinuityLinkPayload(
    string LinkKind,
    string Label,
    string FromLabel,
    string ToLabel,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    string? Mode,
    string? ResourceLabel,
    string? Uncertainty)
    : IGraphPayload;
```

Travel route legs, software deployment handoffs, appointment transitions, inventory dependencies, and task chains can all map to continuity links.

Travel-specific aliases such as `routeLegs` belong in a domain pack or adapter, not in the framework kernel.

### Trace Hooks

Trace is a framework primitive, not a logging afterthought. Applications should
be able to ask "why does this state exist?" and follow the chain through work
item, frame, artifact, interaction spec, user submission, reducer event, graph
mutation, provider call, and evidence.

```csharp
public interface ITraceHook
{
    string Id { get; }
    ValueTask OnTraceAsync(
        TraceHookContext context,
        CancellationToken cancellationToken = default);
}

public interface ITraceReader
{
    ValueTask<IReadOnlyList<TraceRecord>> ReadSessionAsync(
        string sessionId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<TraceRecord>> ReadSubjectAsync(
        TraceSubject subject,
        CancellationToken cancellationToken = default);
}
```

Hooks are how product code builds indexes, analytics, read models, audit views,
external synchronization, and safety monitors without taking ownership of the
kernel state machine.

### Runtime Hooks

Runtime hooks are phase-based extension points inside the orchestration loop.
They can observe snapshots and, when the phase allows it, return typed
directives that the runtime validates and traces.

```text
BeforeFrameDispatch
AfterArtifactValidated
BeforeReduction
AfterReduction
BeforeFlow
AfterTraceCommitted
```

Hooks do not receive a mutable graph. A hook that wants to affect execution
returns a directive such as `AddWorkItem`, `BlockWorkItem`,
`AugmentFrameContext`, `ReplacePromptDraft`, `RequestUserInteraction`, or
`StopPath`.

### Read Model Materializers

Read model materializers derive presentation state from graph, work items, and
trace records. They are the framework-supported way to show projections of work
flowing through the system without treating the presentation layer as canonical
state.

Examples include work queues, dependency graphs, trace timelines, itineraries,
review checklists, and status boards. The materializer contract is generic; the
read model content can be domain-specific.

### Builder And DI Composition

The public composition surface should follow normal .NET conventions:

```csharp
builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddFrame<ClarifyMissingIntentFrame>()
        .AddFlowRule<MissingFactBeforeContinuationRule>()
        .AddTraceHook<MyTraceHook>()
        .AddRuntimeHook<MyRuntimeHook>()
        .AddReadModelMaterializer<MyWorkProjectionMaterializer>();
});
```

The builder is mutable during application startup. `Build()` validates the
registration graph and returns a frozen runtime.

## Extension Points

### Registries

```csharp
public interface IFrameRegistry
{
    void Register<TFrame>() where TFrame : ICapabilityFrameDefinition;
    ICapabilityFrameDefinition Resolve(string workItemKind);
}

public interface IGraphPayloadRegistry
{
    void Register<TPayload>() where TPayload : IGraphPayload;
    PayloadDescriptor Resolve(string kind, string schemaVersion);
}

public interface IFrameFlowRegistry
{
    void Add<TFlowRule>() where TFlowRule : IFrameFlowRule;
    IReadOnlyList<IFrameFlowRule> OrderedRules { get; }
}

public interface ITraceReader
{
    ValueTask<IReadOnlyList<TraceRecord>> ReadSessionAsync(string sessionId);
    ValueTask<IReadOnlyList<TraceRecord>> ReadSubjectAsync(TraceSubject subject);
}
```

### Application Composition

```csharp
builder.Graph.RegisterPayload<TimeWindowPayload>();
builder.Graph.RegisterPayload<ContinuityLinkPayload>();

builder.Frames.Register<ClarifyMissingIntentFrame>();
builder.Frames.Register<ResearchCandidateSetFrame>();
builder.Frames.Register<AssessCommitmentReadinessFrame>();

builder.Flow.Add<MissingFactBeforeContinuationRule>();
builder.Flow.Add<ConcreteContinuityBeforeCommitmentRule>();

builder.DomainPacks.Add<TravelDemoPack>();
```

## Authority Boundaries

Authority policy should not lead the extraction. The current code already carries `NodeAuthority`, but policy authoring needs more runtime pressure before it becomes a DSL.

Initial framework behavior:

- frame definitions declare what actor may produce an output,
- output contracts validate shape,
- reducers choose node authority,
- interaction specs enforce user confirmation,
- frame flow rules enforce confirmation and provider boundaries.

Later authority DSL:

```csharp
Authority.For<ContinuityCandidatePayload>()
    .ModelMayPropose()
    .UserMustSelectBeforeAccepted();

Authority.For<MockBookingPayload>()
    .ProviderMayCreate()
    .UserMustConfirm();
```

Do not implement this until frame definitions, typed contracts, and frame flow have been migrated.

## Migration Proof Criteria

An abstraction is accepted only when:

- at least one existing harness behavior uses it,
- tests prove behavior did not regress,
- authoring code got simpler,
- the runtime switch or monolithic validator got smaller,
- no product-domain-specific knowledge moved into the kernel.
