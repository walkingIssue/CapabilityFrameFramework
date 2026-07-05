# Framework Features

These are framework features, not product-domain features. They should remain
usable for travel planning, document review, software delivery, research,
tutoring, or any other model-mediated work.

## Builder And Runtime

Applications configure the framework through a mutable builder and then call
`Build()` to produce a frozen runtime.

```csharp
var runtime = CapabilityFrameRuntime
    .CreateBuilder()
    .UseInMemoryStores()
    .AddFrame<ClarifyMissingIntentFrame>()
    .AddFlowRule<MissingFactBeforeContinuationRule>()
    .AddTraceHook<MyTraceHook>()
    .AddRuntimeHook<MyRuntimeHook>()
    .AddReadModelMaterializer<MyWorkProjectionMaterializer>()
    .Build();
```

The builder owns composition. The built runtime owns orchestration. Stores own
session state.

The current runtime supports a serial in-memory loop:

- `StartSessionAsync(...)` creates a durable session snapshot,
- `RunUntilBlockedAsync(...)` executes open work items until completion,
  user interaction, an unhandled work item, or a max-turn guard,
- `SubmitInteractionAsync(...)` stores a user submission, reduces it through a
  registered submission reducer, dispatches flow rules, refreshes read models,
  and resumes execution.

This proves the kernel loop without baking in a product domain. Production
storage and concrete provider clients are still outside the current slice.

## Dependency Injection

.NET applications should be able to configure the framework through
`IServiceCollection` and consume `ICapabilityFrameRuntime` from DI.

```csharp
builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddFrame<ClarifyMissingIntentFrame>()
        .AddFlowRule<MissingFactBeforeContinuationRule>()
        .AddTraceHook<MyTraceHook>()
        .AddReadModelMaterializer<MyWorkProjectionMaterializer>();
});
```

This keeps the public API familiar to .NET authors and makes frames, hooks,
flow rules, and materializers replaceable in tests.

## Modules

Domain packs and product packages can compose registrations through modules.

```csharp
public sealed class TravelDemoModule : ICapabilityFrameModule
{
    public void Configure(ICapabilityFrameBuilder builder)
    {
        builder
            .AddFrame<TravelResearchFrame>()
            .AddFlowRule<TravelContinuityRule>()
            .AddReadModelMaterializer<ItineraryReadModelMaterializer>();
    }
}
```

Modules must not require kernel edits. If a domain pack needs a runtime switch,
the abstraction is leaking.

## Runtime Hooks

Hooks run at named phases in the runtime loop:

- `BeforeFrameDispatch`
- `AfterArtifactValidated`
- `BeforeReduction`
- `AfterReduction`
- `BeforeFlow`
- `AfterTraceCommitted`

Hooks can be read-only or can propose directives. They do not directly mutate
canonical graph state.

```text
Hook observes snapshot
-> hook returns directives or read-model patches
-> runtime validates and traces them
-> reducers/flow apply accepted changes
```

The contract already names directive kinds such as adding work, blocking work,
requesting user clarification, replacing a prompt draft, and stopping a path.
The current runtime safely dispatches hook phases and accepts read-model
patches. Validated directive application is still pending, so application code
must not assume those directives affect canonical state yet.

## Inference Provider Actor

The runtime includes `InferenceProviderFrameActor`, an `IFrameActor` adapter
over the domain-neutral `IInferenceProvider` contract.

```csharp
builder.Services.AddSingleton<IInferenceProvider, MyProviderClient>();

builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddFrame<MyFrame>()
        .AddInferenceProviderActor();
});
```

The actor handles model-backed frame actors, builds an
`InferenceProviderRequest` from the frame prompt, manifest, output contract,
local context, actor kind, and optional model id, extracts JSON from provider
text, deserializes it to the frame output type, and attaches
provider/model/token metadata to trace attributes.

Concrete provider clients are intentionally not in the kernel. OpenAI,
OpenRouter, Groq, local models, or hosted internal models can each implement
`IInferenceProvider` without changing frame or runtime code.

## Output Validators

Output validators are registered framework extensions:

```csharp
framework.AddOutputValidator<MyOutputValidator>();
```

Validators run after actor output is normalized and before reducers can mutate
state. If a validator returns an error, the runtime stores a rejected artifact,
marks the frame rejected, blocks the work item, emits a rejection trace, and
returns `RuntimeRunStatus.ArtifactRejected`.

The first built-in validator is `InteractionSpecOutputValidator`. It checks
that model-generated interaction specs have a non-empty intent, legal component
ids, allowed primitive names, and valid JSON object params. This protects the
stored interaction boundary without adding domain assumptions.

## Read Model Materializers

Read model materializers derive presentation state from graph, work items, and
trace. They are the right place to show projections of work flowing through the
framework.

Examples:

- current work queue,
- dependency graph view,
- trace timeline,
- user-facing itinerary,
- document review checklist,
- software delivery status board.

The read model can be domain-specific. The materializer contract remains
generic.

The current runtime refreshes registered materializers after execution and
after accepted interaction submissions. Materializers remain read-only: they
derive views from session, graph, open work items, and trace.

## Multi-Actor Orchestration

The framework should support many actor bindings: user, harness, provider,
small model, strong model, verifier model, or domain-specific agent role.

The invariant stays serial per unit of work:

```text
one work item
one active capability frame
one active actor
one validated output
one traced reduction
```

Independent work items can become parallel later, but a single work item should
remain serial and traceable.

## Current Implementation Slice

The current runtime slice implements:

- `CapabilityFrameRuntime.CreateBuilder()`,
- `ICapabilityFrameBuilder.Build()`,
- in-memory store mode selection,
- frame registration,
- actor registration,
- output validator registration,
- flow rule registration,
- trace hook registration,
- runtime hook registration,
- read model materializer registration,
- interaction submission reducer registration,
- module registration,
- DI integration through `AddCapabilityFrameRuntime`,
- build-time validation for duplicate ids and missing store configuration,
- session creation,
- serial frame execution,
- inference-provider actor adapter,
- artifact persistence,
- output validation before reduction,
- reducer-batch application,
- stored interaction specs,
- durable user submissions,
- submission-to-state reduction,
- flow-rule dispatch,
- trace emission,
- read-model refresh.

The slice intentionally keeps persistence in memory and uses pluggable
`IFrameActor` and `IInferenceProvider` implementations. It does not yet include
concrete provider clients, primitive/submission validator decomposition, or full
hook directive handling.

## Smoke Test

The best smoke tests for this slice are:

1. a non-travel echo composition test,
2. a frame execution test using a scripted actor,
3. an interaction submission test proving user input can resume the runtime.

The composition smoke still looks like:

```text
EchoFrameDefinition
-> SmokeFlowRule
-> SmokeTraceHook
-> SmokeRuntimeHook
-> SmokeReadModelMaterializer
-> Build()
-> resolve runtime from DI
```

Together these prove the runtime can host arbitrary capability work without
travel or planning assumptions.
