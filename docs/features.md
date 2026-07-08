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

The current runtime supports a serial loop over injectable stores:

- `StartSessionAsync(...)` creates a durable session snapshot,
- `RunUntilBlockedAsync(...)` executes open work items until completion,
  user interaction, an unhandled work item, or a max-turn guard,
- `RunReadyBatchAsync(...)` executes one dependency-ready frontier of open work
  items, bounded by a max degree setting, while preserving reducer-owned state
  mutation,
- `SubmitInteractionAsync(...)` stores a user submission, reduces it through a
  registered submission reducer, dispatches flow rules, refreshes read models,
  and resumes execution.

This proves the kernel loop without baking in a product domain. The default
store remains in-memory for tests; `CapabilityFrame.Framework.SqlServer`
provides the first durable SQL Server/Azure SQL store.

## Frame Invocation Packets And Graph Slices

Every model-backed frame is invoked through a `FrameInvocationPacket`. The
packet is the runtime's explicit answer to "what does this actor know right
now?" It contains:

- frame id and frame definition id,
- work item id and kind,
- actor kind,
- capability manifest,
- output contract,
- selected graph slice,
- open work items included for this frame,
- active constraint nodes included for this frame,
- serialized local frame context,
- collapsed prompt.

Frames can implement `IGraphSliceFrameDefinition` to declare a `GraphSliceSpec`.
The current spec supports:

- `NodeKinds` to include only selected graph node kinds,
- `NodeStatuses` to include only selected node statuses,
- `EdgeKinds` to include only selected edge kinds,
- `IncludeOpenWorkItems` to expose or hide open work summaries,
- `TraceWindow` to bound the trace/evidence window.

The default is `GraphSliceSpec.All`, which is convenient for tests and early
proofs. Production frames should prefer smaller slices so chat history never
becomes canonical memory. The graph, read models, and trace are memory; the
prompt receives only the selected projection needed by the current frame.

## Work Item Scheduling

`WorkItemSchedule` adds domain-neutral scheduling metadata to work items:

- `groupId` for grouping related work,
- `laneId` for UI/runtime lanes,
- `dependsOnWorkItemIds` for work-item joins,
- `executionKind` for foreground, background, or long-horizon intent,
- `joinPolicy` for all/any/quorum dependency readiness.

The runtime treats graph state and work item completion as readiness gates. A
work item is ready when its required graph nodes are accepted/final and its
scheduled work-item dependencies satisfy the join policy. If open work exists
but all open work is dependency-blocked, the runtime returns
`RuntimeRunStatus.WaitingForDependencies`.

`reductionMode` controls whether a validated artifact mutates canonical state
immediately:

- `Immediate` is the default and preserves the normal frame lifecycle:
  validated artifact, reducer, graph/events/work mutations, flow.
- `DeferredToBarrier` stores and traces the validated artifact, marks the lane
  frame as `Deferred`, closes the lane work item, and skips the frame reducer.
  A downstream join work item can depend on those lanes and receive their
  accepted artifacts through `FrameExecutionContext.ParallelGroup`.

This is a safe scheduling frontier, not a domain workflow engine. The current
implementation preserves one serialized reducer/state-mutation path. Hosts can
use `RunReadyBatchAsync(...)` to process the current ready frontier and render
parallel lanes. Barrier fan-in lets applications collect lane artifacts and
commit one canonical reducer result before they need full streaming merge and
conflict semantics.

YAML modules can seed scheduled work through `deployment.workItems`:

```yaml
deployment:
  workItems:
    - id: collect_a
      workItemKind: EchoWork
      goal: Collect the first independent lane.
      schedule:
        groupId: intake
        epochId: epoch_1
        laneId: lane_a
        executionKind: Background
        reductionMode: DeferredToBarrier
    - id: collect_b
      workItemKind: EchoWork
      goal: Collect the second independent lane.
      schedule:
        groupId: intake
        epochId: epoch_1
        laneId: lane_b
        executionKind: Background
        reductionMode: DeferredToBarrier
    - id: synthesize
      workItemKind: EchoWork
      goal: Join the independent lanes.
      schedule:
        groupId: intake
        epochId: epoch_1
        laneId: synthesis
        dependsOnWorkItemIds:
          - collect_a
          - collect_b
        joinPolicy: All
```

If a module does not define `deployment.workItems`, the legacy
`entryFrameId`/`entryWorkItemKind` deployment entry still creates one default
entry work item.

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

The contract already names directive kinds such as adding work, blocking work,
requesting user clarification, replacing a prompt draft, and stopping a path.
The current runtime safely dispatches hook phases and accepts read-model
patches. Validated directive application is still pending, so application code
must not assume those directives affect canonical state yet.

## Inference Provider Actor

The runtime includes `InferenceProviderFrameActor`, an `IFrameActor` adapter
over the domain-neutral `IInferenceProvider` contract.

```csharp
builder.Services.AddSingleton<IInferenceProvider, MyProviderClient>();

builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddFrame<MyFrame>()
        .AddInferenceProviderActor();
});
```

The actor handles model-backed frame actors, builds an
`InferenceProviderRequest` from the frame prompt, manifest, output contract,
local context, actor kind, and optional model id, extracts JSON from provider
text, deserializes it to the frame output type, and attaches
provider/model/token metadata to trace attributes.

Concrete provider clients are intentionally not in the kernel. OpenAI,
OpenRouter, Groq, local models, or hosted internal models can each implement
`IInferenceProvider` without changing frame or runtime code.

## Microsoft Chat Client Actor

`CapabilityFrame.Framework.Microsoft` adds a Microsoft substrate adapter over
`Microsoft.Extensions.AI.IChatClient`.

```csharp
framework.AddMicrosoftChatClientActor(chatClient);
```

The adapter receives the framework's `FrameInvocationPacket`, sends only the
current frame instructions, output contract, manifest, and selected graph slice
to the chat client, then parses the JSON response back into the frame output
type. It does not use Microsoft HarnessAgent as the default executor, because
the framework owns memory selection, authority, reducer mutation, and trace.

## Audit Modes

Each session declares a deterministic `WorkflowAuditMode`:

```csharp
public enum WorkflowAuditMode
{
    ResultGraphOnly,
    AgentExecutionTrace,
    DebugStepThrough
}
```

`ResultGraphOnly` is the default "let it rip" mode. The framework records its
normal graph, artifacts, state events, read models, and trace, but the Microsoft
chat-client adapter does not capture raw chat request/response records.

`AgentExecutionTrace` enables agent substrate capture. The Microsoft chat-client
adapter records a `MicrosoftChatClientAuditRecord` through an injected
`IMicrosoftChatClientAuditSink`. That record is correlated with session id,
frame id, frame definition id, work item id, work item kind, and audit mode.
Hosts decide whether sensitive data is included; when disabled, message and
response text are redacted but lengths, model metadata, and usage metadata are
still captured.

`DebugStepThrough` combines agent execution tracing with compiled debug workflow
instrumentation. A debug workflow can register the generated debug dump hook so
the runtime emits `debug.json_dumps`, returns `RuntimeRunStatus.DebugPaused`,
and resumes only when the host invokes the runtime again.

The important deployment invariant: audit capture is selected per session/run,
not hidden behind a global always-on client. Hosts should build or resolve the
Microsoft chat client per tenant/workflow/session policy and attach middleware,
OpenTelemetry, or audit sinks only for `AgentExecutionTrace` and
`DebugStepThrough`.

Audit sink implementations:

- `InMemoryMicrosoftChatClientAuditSink` stores records for tests, demos, and
  host-managed read APIs.
- `CompositeMicrosoftChatClientAuditSink` fans out a record to multiple sinks,
  for example durable storage plus telemetry.
- `ActivitySourceMicrosoftChatClientAuditSink` emits a client activity named
  `capability_frame.microsoft.chat` with frame/session/work-item correlation
  tags. Payload JSON is opt-in through
  `MicrosoftChatClientActivityAuditSinkOptions.IncludeJsonPayloads`; by default
  the sink emits correlation and mode metadata only.

## SQL Server Store

`CapabilityFrame.Framework.SqlServer` adds:

```csharp
framework.UseSqlServerStores(connectionString);
```

The schema stores framework envelopes in relational tables and task graph
nodes/edges in SQL Server graph tables. Runtime writes are transactional and
can be reloaded after process restart. The first implementation persists and
reloads runtime snapshots through the durable schema; later query APIs should
load frame-specific graph slices directly instead of hydrating every envelope.

## YAML Authoring Compiler

`CapabilityFrame.Framework.Authoring` compiles declarative YAML definition
bundles into builder registrations.

```csharp
var module = new CapabilityModuleYamlCompiler().CompileFile("module.yaml");
framework.AddCompiledModule(module);
```

The compiler supports local `$ref` references, cycle diagnostics,
source-positioned errors, known interaction primitive validation, and C# type
binding for frames, flow rules, hooks, actors, validators, materializers, and
submission reducers. Reducer logic stays in C# in this slice.

The compiler also supports a componentized authoring lane for frames and
model-callable tools. A YAML frame component can declare its id, work item kind,
actor, prompt templates, allowed UI primitives, attached tools, output
contract metadata, and transition policy. The compiler preserves that
definition as a `CompiledFrameComponentDefinition` and emits a separate C#
source file for the frame class. Tool components work the same way: YAML
declares the model-visible tool component and the compiler emits a separate C#
catalog class that can later be bound to a real skill, MCP tool, or typed .NET
tool adapter.

The same compiler can be invoked through the CLI/dotnet-tool project:

```powershell
capability-frame compile `
  --input workflows\support.workflow.yaml `
  --out src\Support.Api\Generated\SupportWorkflow `
  --namespace Support.Api.Generated.SupportWorkflow `
  --clean
```

The tool writes deterministic source files, a generated builder registration
extension, and `capability-frame.generated.json`. It does not configure
providers, stores, tenant policy, or secrets; host applications keep those in
normal .NET DI. See [Capability Frame Compiler Tool](compiler-tool.md) for the
exact command contract, expected YAML shape, generated output shape, and
do/don't guidance.

```yaml
module:
  id: support.workflow

tools:
  - name: BuildSupportPriorityCheckpoint
    className: BuildSupportPriorityCheckpointTool
    namespace: Generated.Support.Tools
    description: Builds the support priority checkpoint primitive.
    skillRef: ./skills/support-priority.yaml
    bindingType: Support.Workflow.Tools.SupportPriorityCheckpointBinder

frames:
  - id: support.triage
    className: SupportTriageFrame
    namespace: Generated.Support.Frames
    workItemKind: support.triage
    actor: SmallModel
    tools:
      - BuildSupportPriorityCheckpoint
    allowedPrimitives:
      - SupportPriorityCheckpoint
    prompt:
      system: |
        You triage one support request and return one interaction spec.
      user: |
        Goal: {{goal}}
        Initial query: {{initialUserQuery}}
    output:
      type: InteractionSpecOutput
      artifactKind: SupportPriorityInteraction
      requiresStoredInteractionSpec: true
    transition:
      mayReduce: true
      requiresUserInteraction: true

deployment:
  entryFrameId: support.triage
```

Prompts can be authored as a stack of layers. The compiler collapses the stack
into `PromptSpec.SystemInstructions` and `PromptSpec.UserPrompt` before runtime
dispatch, while retaining the original `CompiledPromptLayerDefinition` entries
for artifact inspection and authoring surfaces. Layers can live in separate
YAML files and be reused through local `$ref`.

```yaml
# prompts.yaml
layers:
  - layer: L5Kernel
    text: |
      You are operating inside a capability-frame runtime.
      Emit only the contracted artifact; never mutate state directly.
  - layer: L3Duty
    text: |
      You are the intake frame. Decide which implementation direction should be developed first.
  - layer: L1Capabilities
    includeTools: true
    includePrimitiveCatalog: true
    includeOutputContract: true
  - layer: L0UserInterjection
    role: user
    text: |
      Current user request: {{goal}}
```

```yaml
frames:
  - id: coding.intake
    workItemKind: coding.intake
    tools:
      - BuildCodingTaskDirectionCards
    allowedPrimitives:
      - CodingTaskDirectionCards
    prompt:
      stack:
        - $ref: ./prompts.yaml#/layers/0
        - $ref: ./prompts.yaml#/layers/1
        - $ref: ./prompts.yaml#/layers/2
        - $ref: ./prompts.yaml#/layers/3
```

This is intentionally closer to agent-framework-style declarative authoring,
but the semantics remain ours:

- YAML composes components and prompt surfaces.
- Generated frame files are ordinary C# source files.
- Reducers, validators, hooks, materializers, and complex flow rules still bind
  to explicit C# classes.
- Unknown primitives and undeclared tool references fail compilation with
  source-linked diagnostics.
- The generated files are available through
  `CompiledCapabilityModule.GeneratedSourceFiles` so a host can write them to
  disk, include them in a build, show them in an artifact pane, or feed them
  into a later compilation step.
- The CLI compiler tool writes those generated files to disk and emits a
  builder registration extension for generated frame/debug components.

Current limitation: the CLI writes source; it does not dynamically compile or
load assemblies. Host applications include the generated files in their normal
.NET build and keep registering hand-written reducers, hooks, validators,
materializers, stores, providers, and product DTO adapters in application code.

### Runtime And Debug Workflow Variants

The authoring compiler emits two workflow variants for generated frame/tool
components:

- `runtime`: the deployable workflow target intended for normal execution.
- `debug`: a separate generated workflow target intended for inspected
  execution, checkpoint surfaces, and step-by-step UI tooling.

The variants are separate source targets, not a hidden runtime flag. Runtime
files keep the author-provided class names and namespaces. Debug files are
emitted under `Debug/`, use `Debug` class suffixes, and include a deterministic
debug dump runtime hook. The model-facing frame prompt is unchanged; the agent
does not need to know that the workflow is running in debug mode.

For example, one YAML frame named `CodingIntakeFrame` produces:

```text
Frames/CodingIntakeFrame.cs                  variant: runtime
Tools/BuildCodingTaskDirectionCardsTool.cs   variant: runtime
Debug/Frames/CodingIntakeFrameDebug.cs       variant: debug
Debug/Tools/BuildCodingTaskDirectionCardsToolDebug.cs variant: debug
Debug/Hooks/CodingAgentWorkflowDebugJsonDumpHook.cs variant: debug
```

This lets hosts compile and deploy either workflow variant against the same
work item shape. The runtime remains deterministic and generic; debug behavior
is authored/compiled into the workflow target.

The generated debug hook uses the framework's runtime hook phases to serialize
the input/output boundary context at each step into append-only read-model
patches keyed by `debug.json_dumps`. It captures frame dispatch input, actor
output payloads, validation results, artifact/reducer/flow boundaries, and the
post-trace state visible to the host UI.

When a debug dump hook runs it requests a runtime pause. The runtime coalesces
all pause requests during the current atomic frame turn, persists the produced
debug dump patches with the session snapshot, and returns
`RuntimeRunStatus.DebugPaused`. A host can poll/read the session, render the
debug JSON dumps, and call `RunUntilBlockedAsync(...)` again to continue. If
the paused turn opened a user interaction, the follow-up call returns
`RuntimeRunStatus.WaitingForUser`.

Current limitation: pause happens at the safe committed turn boundary, not
halfway through a frame invocation. The debug patches still include the
internal hook phases from that turn, but true instruction-pointer stepping
inside one frame would require a resumable runtime state machine.

## Output Validators

Output validators are registered framework extensions:

```csharp
framework.AddOutputValidator<MyOutputValidator>();
```

Validators run after actor output is normalized and before reducers can mutate
state. If a validator returns an error, the runtime stores a rejected artifact,
marks the frame rejected, blocks the work item, emits a rejection trace, and
returns `RuntimeRunStatus.ArtifactRejected`.

The first built-in validator is `InteractionSpecOutputValidator`. It checks
that model-generated interaction specs have a non-empty intent, legal component
ids, allowed primitive names, and valid JSON object params. This protects the
stored interaction boundary without adding domain assumptions.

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

The current runtime refreshes registered materializers after execution and
after accepted interaction submissions. Materializers remain read-only: they
derive views from session, graph, open work items, and trace.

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
- injectable runtime stores,
- in-memory and SQL Server store modes,
- frame registration,
- actor registration,
- output validator registration,
- flow rule registration,
- trace hook registration,
- runtime hook registration,
- read model materializer registration,
- interaction submission reducer registration,
- module registration,
- DI integration through `AddCapabilityFrameRuntime`,
- build-time validation for duplicate ids and missing store configuration,
- session creation,
- serial frame execution,
- explicit frame invocation packets,
- inference-provider actor adapter,
- Microsoft `IChatClient` actor adapter,
- artifact persistence,
- output validation before reduction,
- reducer-batch application,
- stored interaction specs,
- durable user submissions,
- submission-to-state reduction,
- flow-rule dispatch,
- trace emission,
- read-model refresh.

The slice intentionally keeps provider choice pluggable. It does not yet include
primitive/submission validator decomposition, direct SQL graph-slice query APIs,
or full hook directive handling.

## Smoke Test

The best smoke tests for this slice are:

1. a non-travel echo composition test,
2. a frame execution test using a scripted actor,
3. a Microsoft chat-client adapter test,
4. a YAML compiler `$ref` and diagnostics test,
5. an interaction submission test proving user input can resume the runtime.

The composition smoke still looks like:

```text
EchoFrameDefinition
-> SmokeFlowRule
-> SmokeTraceHook
-> SmokeRuntimeHook
-> SmokeReadModelMaterializer
-> Build()
-> resolve runtime from DI
```

Together these prove the runtime can host arbitrary capability work without
travel or planning assumptions.
