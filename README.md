# Capability Frame Framework

Framework extraction workspace for the capability-gated planning harness.

This repo starts as a design and migration track. The current proof implementation
lives in:

`C:\Users\Bartek\Documents\Playground\capability-gated-planning-harness`

The goal is to extract a domain-neutral framework for model-governed workflows:

- typed graph payloads over durable JSON envelopes,
- authorable capability frames,
- validated model output contracts,
- frame flow routing and guard policies,
- reducer batches with traceable state events,
- stored interaction specs and submission parsing,
- projection materializers,
- domain packs layered outside the kernel.

Core invariant:

```text
The framework is the authority state machine.

The model never owns state.
The framework exposes scoped capabilities to exactly one active actor at a time.
Models produce frame-scoped artifacts.
Users act through stored, validated interaction specs.
The framework alone reduces artifacts and submissions into canonical graph state.
Projection is derived from graph state.
Every mutation is traceable to its frame, artifact, submission, and evidence.
```

Start here:

- [Framework Design](docs/framework-design.md)
- [Implementation Plan](docs/implementation-plan.md)

