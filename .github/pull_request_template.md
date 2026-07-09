## Summary

<!-- What changed? Keep this short and concrete. -->

## Why

<!-- What problem, invariant, or developer workflow does this support? -->

## Framework Area

<!-- Check every area touched. -->

- [ ] Abstractions / public contracts
- [ ] Runtime execution loop
- [ ] Frames / manifests / invocation packets
- [ ] Reducers / flow rules / state events
- [ ] Graph / read models / trace
- [ ] Interaction specs / user submissions
- [ ] Scheduling / async / fan-out fan-in
- [ ] YAML authoring compiler
- [ ] CLI compiler tool
- [ ] Microsoft adapter / IChatClient
- [ ] SQL Server store
- [ ] Skills / MCP / external tooling integration
- [ ] Authority / roles / policy boundaries
- [ ] Tests / samples
- [ ] Documentation

## Authority And State-Machine Check

<!-- These are the core framework invariants. Mark N/A only when truly unrelated. -->

- [ ] The model does not own canonical state.
- [ ] Reducers remain the only path into graph mutation.
- [ ] User actions go through stored, validated interaction specs when applicable.
- [ ] Frame context is explicit and scoped; prompt history is not canonical memory.
- [ ] Tool/context access is deny-by-default or unchanged.
- [ ] External side effects are behind explicit policy or unchanged.

Notes:

<!-- Any policy/authority nuance, especially for tools, MCP, skills, providers, graph slices, or side effects. -->

## Testing

<!-- List commands run and important results. -->

- [ ] `dotnet test CapabilityFrameFramework.slnx --no-restore`
- [ ] Added or updated focused tests
- [ ] Not run

Details:

```text

```

## Generated Or Compiler Output

<!-- If this PR changes generated files, compiler output, or manifests, explain how they were produced. -->

- [ ] No generated output changed
- [ ] Generated output changed and command is documented below

Command:

```powershell

```

## Compatibility / Migration Notes

<!-- Public API, YAML shape, storage schema, or runtime behavior changes. -->

- [ ] No public contract changes
- [ ] Public contract changed
- [ ] Storage schema changed
- [ ] YAML/compiler contract changed
- [ ] Runtime behavior changed

Notes:

<!-- Anything users of the framework need to know. -->

## Review Notes

<!-- Point reviewers at the most important files or decisions. -->

