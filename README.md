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
    in-memory session state, serial work-item execution, output validation,
    flow dispatch, trace emission, read-model refresh, stored interaction
    specs, durable user submissions, and interaction-submission reducers.

  CapabilityFrame.Framework.StandardFrames/
    Optional framework-supplied frame definitions and payloads.
    The first implemented frame is ClarifyMissingIntent.

tests/
  CapabilityFrame.Framework.Tests/
    Contract and helper tests proving typed payload registration,
    typed graph reads, reducer batch writes, registry behavior,
    runtime builder/DI behavior, frame execution, interaction submission
    resume behavior, inference-provider actor execution, output validation rejection,
    and the ClarifyMissingIntent standard frame.
```

Still pending before the framework should be treated as production-ready:

- concrete provider clients such as OpenAI/OpenRouter/Groq adapters,
- decomposed primitive and submission validators,
- validated runtime hook directive handling,
- persistence stores beyond in-memory,
- richer trace/read/query APIs,
- package-quality testing helpers.

Run:

```powershell
dotnet test CapabilityFrameFramework.slnx
```
