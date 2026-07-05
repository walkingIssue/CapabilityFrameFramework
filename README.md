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

## Current Implementation

The first milestone is in place:

```text
src/
  CapabilityFrame.Framework.Abstractions/
    Durable envelopes, typed payload contracts, frame contracts,
    reducer contracts, flow contracts, provider contracts.

  CapabilityFrame.Framework.Core/
    Typed graph reader, payload registry, frame registry,
    flow registry, reducer batch builder, JSON payload helpers.

  CapabilityFrame.Framework.Runtime/
    DI-friendly builder, frozen runtime descriptor, module registration,
    hook/materializer registration, and build-time validation.

  CapabilityFrame.Framework.StandardFrames/
    Optional framework-supplied frame definitions and payloads.
    The first implemented frame is ClarifyMissingIntent.

tests/
  CapabilityFrame.Framework.Tests/
    Contract and helper tests proving typed payload registration,
    typed graph reads, reducer batch writes, registry behavior,
    runtime builder/DI behavior, and the ClarifyMissingIntent standard frame.
```

Run:

```powershell
dotnet test CapabilityFrameFramework.slnx
```
