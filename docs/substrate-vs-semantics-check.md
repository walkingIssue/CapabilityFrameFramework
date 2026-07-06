# Substrate vs Semantics Check

This is the repo-local metacognitive policy for migration work.

Before each implementation slice, classify the change:

- **Microsoft substrate**: chat clients, provider adapters, tool invocation substrate,
  telemetry, and optional workflow execution.
- **Framework semantic layer**: authority state machine, task graph, frame-scoped
  context, output contracts, typed interactions, reducers, trace, and read models.
- **Domain/application code**: travel, coding-agent, or product-specific payloads,
  prompts, reducers, and projections.

Use the Microsoft substrate when it does not weaken framework invariants. Keep
custom framework code where the product shape depends on:

- model output never mutating canonical state directly,
- graph and trace acting as memory instead of chat history,
- user input arriving through stored validated interaction specs,
- reducers owning every state mutation,
- frame context being selected explicitly rather than auto-appended.

Every migration slice should carry a small proof:

- one existing behavior remains covered,
- one new substrate path is covered,
- no domain concept leaks into the framework packages.

If a slice cannot satisfy those checks, split it smaller.
