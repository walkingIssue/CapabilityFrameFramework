# Capability Frame Framework

Framework extraction workspace for capability-frame applications.

This repo is the framework extraction track. The current product proof
implementation lives in:

`C:\Users\Bartek\Documents\Playground\capability-gated-planning-harness`

The goal is to extract a domain-neutral framework for traceable model-mediated work:

- typed graph payloads over durable JSON envelopes,
- authorable capability frames,
- validated model output contracts,
- frame flow routing and guard policies,
- reducer batches with traceable state events,
- stored interaction specs and submission parsing,
- trace readers and hooks,
- derived read model materializers,
- DI-friendly runtime builder,
- domain packs layered outside the kernel.

Core invariant:

```text
The framework is the authority state machine.

The model never owns state.
The framework exposes scoped capabilities to exactly one active actor at a time.
Models produce frame-scoped artifacts.
Users act through stored, validated interaction specs.
The framework alone reduces artifacts and submissions into canonical graph state.
Read models are derived from graph and trace state.
Every mutation is traceable to its work item, frame, artifact, submission, provider call, and evidence.
```

Start here:

- [Definitions](docs/definitions.md)
- [Features](docs/features.md)
- [Framework Design](docs/framework-design.md)
- [Implementation Plan](docs/implementation-plan.md)
- [Substrate vs Semantics Check](docs/substrate-vs-semantics-check.md)
- [Frontend Handoff: Audit And Debug](docs/frontend-handoff-audit-debug.md)

## Current Implementation

The framework now has a working in-memory execution slice:

```text
src/
  CapabilityFrame.Framework.Abstractions/
    Durable envelopes, typed payload contracts, frame contracts,
    reducer contracts, flow contracts, provider contracts.

  CapabilityFrame.Framework.Core/
    Typed graph reader, payload registry, frame registry,
    flow registry, reducer batch builder, JSON payload helpers,
    and built-in framework validators.

  CapabilityFrame.Framework.Runtime/
    DI-friendly builder, frozen runtime descriptor, module registration,
    actor registration, inference-provider actor adapter, output validator
    registration, hook/materializer registration, build-time validation,
    injectable runtime stores, in-memory session state, serial work-item execution,
    explicit frame invocation packets, output validation,
    flow dispatch, trace emission, read-model refresh, stored interaction
    specs, durable user submissions, and interaction-submission reducers.

  CapabilityFrame.Framework.Microsoft/
    Microsoft.Extensions.AI IChatClient adapter for frame actors. It keeps
    Microsoft as provider substrate while preserving frame-scoped context and
    reducer-owned state mutation. Session audit modes can enable Microsoft
    chat-client audit capture through an injected sink without making capture
    globally always-on.

  CapabilityFrame.Framework.SqlServer/
    SQL Server/Azure SQL runtime store with relational envelope tables and SQL
    Server graph tables for task graph nodes and edges.

  CapabilityFrame.Framework.Authoring/
    YAML definition compiler with local $ref support, source-linked diagnostics,
    primitive validation, C# type binding, componentized frame/tool authoring,
    runtime/debug generated C# source variants, and builder registration
    through compiled modules.

  CapabilityFrame.Framework.StandardFrames/
    Optional framework-supplied frame definitions and payloads.
    The first implemented frame is ClarifyMissingIntent.

tests/
  CapabilityFrame.Framework.CodingAgentWorkflowSmoke/
    Static generated-style coding agent workflow proof. It registers a
    generated frame/tool pair as ordinary C# and runs to a stored interaction
    boundary.

  CapabilityFrame.Framework.Tests/
    Contract and helper tests proving typed payload registration,
    typed graph reads, reducer batch writes, registry behavior,
    runtime builder/DI behavior, frame execution, interaction submission
    resume behavior, inference-provider actor execution, Microsoft chat-client
    actor execution, YAML definition compilation, output validation rejection,
    and the ClarifyMissingIntent standard frame.
```

Still pending before the framework should be treated as production-ready:

- decomposed primitive and submission validators,
- validated runtime hook directive handling,
- SQL graph-slice query APIs that avoid loading full session snapshots,
- production migrations/operational tooling for SQL Server,
- AG-UI or other presentation adapters beyond the current DTO shape,
- richer trace/read/query APIs,
- package-quality testing helpers.

Run:

```powershell
dotnet test CapabilityFrameFramework.slnx
```
