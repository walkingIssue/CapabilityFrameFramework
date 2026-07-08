# Framework Definitions

This framework is not a planner. A planner can be built with it.

The framework provides a traceable execution kernel for model-mediated work:
it controls who may act, what capabilities are exposed, how outputs are
validated, how user interactions are stored, how state changes are reduced,
and how application code can observe and retrieve the resulting trace.

## Core Terms

### Work

Any domain-specific activity the application wants the user, model, provider,
or harness to perform. Planning, research, diagnosis, drafting, scheduling,
analysis, editing, and review are all possible work effects.

### Work Graph

The durable state graph for a session. It stores application facts, proposals,
decisions, constraints, conflicts, derived context, provider results, and other
domain payloads as typed JSON envelopes.

### Work Item

A durable unit of pending work. A work item says that something needs to happen,
but not necessarily how it will happen. A frame definition claims work items of
a specific kind.

### Work Item Schedule

Optional scheduling metadata attached to a work item. It can group work, assign
a lane, declare dependencies on other work items, and state whether the work is
foreground, background, or long-horizon. The schedule is generic; applications
decide what those lanes mean in a product surface.

### Ready Frontier

The set of open work items whose graph and work-item dependencies are currently
satisfied. The runtime can execute a bounded ready frontier without exposing the
full session object to a frame. Canonical graph mutation still flows through
validated artifacts, reducers, and flow rules.

### Deferred Barrier

A parallel fan-in policy where lane frames validate and store artifacts but do
not run their reducers. The lane work items close, a join work item waits for
the configured dependency policy, and the join frame receives the lane artifacts
through `ParallelGroupContext`. The join reducer then commits the canonical
graph mutation.

### Capability Frame

The execution boundary for one active actor. A frame binds a work item to:

- local context,
- active actor,
- capability manifest,
- output contract,
- transition policy,
- reducer.

The model can only act through the capabilities granted by the active frame.

### Frame Component

A declarative authoring unit that can compile into a concrete frame source
file. A frame component names the frame id, work item kind, actor, prompt
templates, allowed tools, allowed interaction primitives, output contract, and
transition policy. It is not a reducer and does not own canonical state
mutation.

### Tool Component

A declarative authoring unit for a model-callable capability exposed inside a
frame manifest. A tool component can point at a skill document, MCP binding, or
typed .NET tool adapter, but the framework still validates that a frame only
references declared tools.

### Prompt Stack

A layered authoring form for a frame prompt. Prompt layers describe separate
concerns such as kernel invariants, world context, frame duty, strategy,
capabilities, operational policy, output contract, evidence window, and current
user interjection. The compiler collapses these layers into the plain
`PromptSpec` consumed by the runtime while preserving the layer metadata for
inspection, generated artifacts, and authoring tools.

### Compiler Tool

The command-line path from declarative workflow YAML to deterministic generated
C# source files. The tool emits frame/tool/debug source, a builder registration
extension, and a manifest. It does not execute workflows, dynamically load
assemblies, configure providers, or own secrets; those remain host application
concerns.

### Capability Manifest

The list of tools, interaction primitives, provider access, and risk policy
available during a frame. The manifest is the concrete authority surface shown
to the actor.

### Output Contract

The schema and primitive allowance for a frame artifact. It validates that the
actor produced a parseable, frame-legal output. It does not decide whether the
domain content is true, useful, or globally optimal.

### Artifact

An output produced by an actor inside a frame. Model artifacts keep raw JSON,
normalized JSON, validation status, and trace links back to the frame.

### Interaction Spec

A stored, validated UI proposal. The user never responds to an ad hoc model
message; the user responds to an interaction spec that the harness accepted.

### User Submission

The user's response to an interaction spec. Submissions are validated against
the stored spec hash and reduced into graph state only by harness code.

### Reducer

Harness-owned code that converts a validated artifact or user submission into
events, graph mutations, interaction specs, work item mutations, and flow
intents. Reducers are the only code path that changes canonical state.

### Frame Flow Rule

A dynamic routing rule that inspects the current graph, frame, artifact,
work item, and reducer intents, then decides whether to add, block, close,
or supersede work. The model may recommend a transition; flow rules choose
what the harness will actually do.

### Trace

The durable chain connecting work items, frames, artifacts, interaction specs,
submissions, state events, graph mutations, provider calls, and evidence. Trace
records are what application code reads to understand why state changed.

### Trace Hook

An application extension point that observes accepted trace records. Hooks let
library users index state, materialize read models, trigger side effects, write
analytics, or synchronize another system without modifying the kernel.

### Read Model

A derived view of graph and trace state for an application surface. An itinerary
is one possible read model, not a kernel concept.

### Domain Pack

An optional package that registers domain payloads, frames, reducers, flow
rules, provider tools, prompts, validators, and read models. Domain packs prove
the framework in concrete use without leaking those domain assumptions into
the kernel.

## Kernel Boundary

The kernel may know about sessions, work items, frames, manifests, contracts,
artifacts, interactions, submissions, reducers, events, graph state, trace, and
flow.

The kernel must not know about a product domain such as travel, medicine,
finance, education, creative writing, or software delivery. Those meanings
belong in application code or domain packs.
