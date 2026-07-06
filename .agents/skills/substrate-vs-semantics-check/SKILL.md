# Substrate vs Semantics Check

Use this skill before implementing capability-frame framework migration work.

## Procedure

1. Classify the change:
   - Microsoft substrate: provider/chat/tool/telemetry/workflow plumbing.
   - Framework semantic layer: authority, graph, frames, output contracts,
     interactions, reducers, trace, read models.
   - Domain/application code: product payloads, prompts, projections, reducers.

2. Prefer Microsoft substrate when it does not weaken framework invariants.

3. Keep framework-owned code for:
   - graph and trace as memory,
   - frame-scoped context,
   - stored interaction specs,
   - reducer-mediated mutation,
   - typed output contracts,
   - authority boundaries.

4. Demand a migration proof:
   - one existing behavior remains tested,
   - one new substrate behavior is tested,
   - no domain concept enters framework packages.

5. If the proof is too large, split the slice smaller.
