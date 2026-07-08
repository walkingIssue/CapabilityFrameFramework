# Capability Frame Framework

A .NET framework for building typed, auditable agent workflows where models
produce artifacts, users act through validated interaction contracts, and the
runtime owns state mutation.

Most agent systems make chat history and tool calls the center of gravity. This
framework uses a stricter execution model:

```text
work item
-> capability frame
-> scoped actor/model context
-> validated artifact
-> reducer-owned graph mutation
-> trace/read-model projection
```

The result is an application kernel for model-mediated work that can be used for
planning, research, coding agents, document review, support triage, workflow
authoring, or any domain where traceability and typed state matter.

## Why This Exists

LLM applications become hard to reason about when the model implicitly owns
memory, routing, and side effects. Capability Frame Framework separates those
responsibilities:

- the model works inside a declared frame with scoped capabilities,
- output is validated before it can affect application state,
- reducers are the only path into canonical graph mutation,
- user interactions are stored and replayable,
- frame context is selected from graph/read-model state instead of unbounded
  chat history,
- every mutation can be traced back to a work item, frame, artifact, submission,
  provider call, and evidence.

This is closer to a typed workflow/runtime kernel than a chatbot wrapper.

## Core Invariant

```text
The framework is the authority state machine.

The model never owns state.
The framework exposes scoped capabilities to exactly one active actor at a time.
Models produce frame-scoped artifacts.
Users act through stored, validated interaction specs.
The framework alone reduces artifacts and submissions into canonical graph state.
Read models are derived from graph and trace state.
Every mutation is traceable.
```

## Quick Start

Register a runtime through the builder:

```csharp
var runtime = CapabilityFrameRuntime
    .CreateBuilder()
    .UseInMemoryStores()
    .AddFrame<MyFrame>()
    .AddFlowRule<MyFlowRule>()
    .AddTraceHook<MyTraceHook>()
    .AddReadModelMaterializer<MyReadModelMaterializer>()
    .AddInferenceProviderActor()
    .Build();
```

Or wire it through normal .NET dependency injection:

```csharp
services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddFrame<MyFrame>()
        .AddInteractionSubmissionReducer<MySubmissionReducer>()
        .AddInferenceProviderActor();
});
```

Run a session:

```csharp
await runtime.StartSessionAsync(new StartSessionRequest(
    sessionId,
    initialUserQuery,
    initialNodes,
    initialEdges,
    initialWorkItems));

var result = await runtime.RunUntilBlockedAsync(sessionId);
```

`RunUntilBlockedAsync` stops at a meaningful boundary: no open work, waiting for
user input, dependency-blocked work, rejected output, missing actor/frame, debug
pause, or max-turn guard.

## What It Provides

- **Capability frames**: explicit execution boundaries for one actor and one
  work item kind.
- **Typed graph memory**: durable graph nodes and edges with typed JSON payloads.
- **Frame invocation packets**: deterministic packets describing exactly what a
  model/actor can see for the current frame.
- **Output contracts and validators**: model output must validate before
  reduction.
- **Reducers**: canonical state mutation happens in application/framework code,
  not in model prose.
- **Flow rules**: application-controlled routing after reductions.
- **Stored interaction specs**: user-facing actions/forms are durable contracts
  that can be submitted, validated, and traced.
- **Read-model materializers**: derive UI/API projections from graph, work
  items, and trace.
- **Runtime hooks**: observe runtime phases and emit read-model/debug patches.
- **Scheduling metadata**: foreground/background/long-horizon work, dependency
  gates, fan-out/fan-in groups, and deferred barrier reduction.
- **Audit modes**: result-graph-only, agent execution trace, and debug
  step-through modes.
- **Provider adapters**: domain-neutral `IInferenceProvider` and
  Microsoft.Extensions.AI `IChatClient` actor adapters.
- **SQL Server store**: durable SQL Server/Azure SQL persistence with relational
  envelope tables and graph tables.
- **YAML authoring compiler**: declarative workflow files compile into
  deterministic C# source, registration extensions, and generated manifests.

## Repository Layout

```text
src/
  CapabilityFrame.Framework.Abstractions/
    Contracts for frames, graph payloads, artifacts, events, reducers,
    interactions, work items, sessions, providers, hooks, and read models.

  CapabilityFrame.Framework.Core/
    Typed graph reader, payload registry, frame registry, reducer batch builder,
    JSON helpers, and built-in validators.

  CapabilityFrame.Framework.Runtime/
    Builder, DI integration, in-memory runtime store, execution loop, actors,
    invocation packets, validation, reducers, flow dispatch, trace emission,
    read-model refresh, interaction submissions, scheduling, and debug pause.

  CapabilityFrame.Framework.Authoring/
    YAML compiler with local $ref support, source-linked diagnostics,
    primitive validation, prompt layers, componentized frame/tool authoring,
    runtime/debug variants, and generated source metadata.

  CapabilityFrame.Framework.Tool/
    CLI/dotnet-tool entry point for compiling YAML workflows into generated
    C# source, registration extensions, and auditable manifests.

  CapabilityFrame.Framework.Microsoft/
    Microsoft.Extensions.AI IChatClient actor adapter and audit sinks.

  CapabilityFrame.Framework.SqlServer/
    SQL Server/Azure SQL runtime store.

  CapabilityFrame.Framework.StandardFrames/
    Optional framework-supplied frames and payloads.

tests/
  CapabilityFrame.Framework.Tests/
    Contract, runtime, actor, compiler, validation, scheduling, and standard
    frame tests.

  CapabilityFrame.Framework.CodingAgentWorkflowSmoke/
    Static generated-style coding-agent workflow proof, including debug pause.
```

## YAML Compiler

The compiler is source-generator-style tooling, not a dynamic runtime loader.
Generated files are normal C# files that the host application compiles,
inspects, commits, and registers through DI.

```powershell
dotnet run --project src\CapabilityFrame.Framework.Tool\CapabilityFrame.Framework.Tool.csproj -- `
  compile `
  --input workflows\support.workflow.yaml `
  --out src\Support.Api\Generated\SupportWorkflow `
  --namespace Support.Api.Generated.SupportWorkflow `
  --variant all `
  --clean
```

The compiler can emit runtime and debug workflow variants. Debug variants add a
deterministic JSON-dump runtime hook so hosts can pause between committed
runtime turns and inspect frame inputs, actor outputs, validation results,
reducer boundaries, flow decisions, and resulting graph/read-model state.

See [Capability Frame Compiler Tool](docs/compiler-tool.md) for the command
contract and YAML shape.

## Microsoft Adapter

`CapabilityFrame.Framework.Microsoft` uses Microsoft as substrate without
handing it authority over memory or mutation. The adapter receives the
framework's `FrameInvocationPacket`, calls an `IChatClient`, parses the
contracted JSON output, and returns a frame artifact to the runtime.

Session audit mode controls whether raw/structured chat-client audit records are
captured:

- `ResultGraphOnly`
- `AgentExecutionTrace`
- `DebugStepThrough`

Audit capture is selected per session/run, not hidden behind a global always-on
client.

## Current Status

This is a working framework prototype, not a polished NuGet package.

Implemented:

- in-memory runtime store,
- SQL Server/Azure SQL store,
- serial execution loop,
- ready-frontier batch execution,
- deferred barrier fan-in for parallel lanes,
- typed graph payloads,
- frame invocation packets and graph slices,
- output validation before reduction,
- reducer-owned state mutation,
- stored interaction specs and submissions,
- submission reducers,
- flow rules,
- trace records,
- read-model materializers,
- runtime hooks,
- debug pause support,
- `IInferenceProvider` actor adapter,
- Microsoft `IChatClient` actor adapter and audit sinks,
- YAML authoring compiler,
- CLI compiler tool,
- generated runtime/debug workflow source variants.

Still intentionally open:

- decomposed primitive and submission validators,
- validated runtime hook directive application,
- direct SQL graph-slice query APIs that avoid full session hydration,
- production migration/operational tooling for SQL Server,
- presentation adapters such as AG-UI,
- richer trace/read/query APIs,
- package-quality samples and test helpers.

## Run Tests

```powershell
dotnet test CapabilityFrameFramework.slnx
```

The current test suite covers builder/DI behavior, typed payload registration,
typed graph reads, reducer batches, runtime execution, interaction submission,
inference-provider actors, Microsoft chat-client actors, YAML compilation,
output validation, scheduling/fan-in behavior, debug pause, and standard frames.

## Documentation

- [Definitions](docs/definitions.md)
- [Features](docs/features.md)
- [Framework Design](docs/framework-design.md)
- [Implementation Plan](docs/implementation-plan.md)
- [Substrate vs Semantics Check](docs/substrate-vs-semantics-check.md)
- [Capability Frame Compiler Tool](docs/compiler-tool.md)
