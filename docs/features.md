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

This gives deterministic product code a controlled way to augment context,
block work, request user clarification, replace a prompt draft, stop a path, or
emit presentation state without violating the framework authority boundary.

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
- flow rule registration,
- trace hook registration,
- runtime hook registration,
- read model materializer registration,
- module registration,
- DI integration through `AddCapabilityFrameRuntime`,
- build-time validation for duplicate ids and missing store configuration.

The slice intentionally does not yet implement the full turn loop. Its purpose
is to prove the public composition surface before execution semantics are added.

## Smoke Test

The best smoke test for this slice is a non-travel echo domain:

```text
EchoFrameDefinition
-> SmokeFlowRule
-> SmokeTraceHook
-> SmokeRuntimeHook
-> SmokeReadModelMaterializer
-> Build()
-> resolve runtime from DI
```

This proves the runtime can host arbitrary capability work without travel or
planning assumptions.
