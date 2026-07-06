# Frontend Handoff: Audit Modes And Debug Runs

This note is for the frontend agent implementing UI support for the latest
framework runtime changes. The framework now distinguishes normal execution,
agent execution tracing, and deterministic debug step-through.

## Repository Map

Frontend application:

```text
C:\Users\Bartek\Documents\Playground\capability-gated-planning-harness\frontend\Harness.Web
```

This is the React/Vite UI currently served at `http://127.0.0.1:5173/`.

Workflow authoring backend API:

```text
C:\Users\Bartek\Documents\Playground\capability-frame-yaml-workflow-studio\src\CapabilityFrame.YamlWorkflowStudio.Api
```

Workflow authoring backend/domain library:

```text
C:\Users\Bartek\Documents\Playground\capability-frame-yaml-workflow-studio\src\CapabilityFrame.YamlWorkflowStudio
```

Framework/kernel repo:

```text
C:\Users\Bartek\Documents\Playground\capability-frame-framework
```

Framework projects touched by this audit/debug slice:

```text
C:\Users\Bartek\Documents\Playground\capability-frame-framework\src\CapabilityFrame.Framework.Abstractions
C:\Users\Bartek\Documents\Playground\capability-frame-framework\src\CapabilityFrame.Framework.Runtime
C:\Users\Bartek\Documents\Playground\capability-frame-framework\src\CapabilityFrame.Framework.Core
C:\Users\Bartek\Documents\Playground\capability-frame-framework\src\CapabilityFrame.Framework.Microsoft
C:\Users\Bartek\Documents\Playground\capability-frame-framework\src\CapabilityFrame.Framework.Authoring
```

Backend API surfacing work should happen in the workflow studio API repo. Core
runtime semantics live in the framework repo. UI rendering and controls live in
the frontend application directory.

## User-Facing Modes

Expose an audit/debug mode control when starting or deploying a workflow.

```csharp
public enum WorkflowAuditMode
{
    ResultGraphOnly,
    AgentExecutionTrace,
    DebugStepThrough
}
```

Suggested UI labels:

- `Let it rip`: maps to `ResultGraphOnly`
- `Audit`: maps to `AgentExecutionTrace`
- `Debug`: maps to `DebugStepThrough`

`ResultGraphOnly` is the default. It records the framework graph, artifacts,
state events, read models, and trace, but does not capture Microsoft chat
request/response records.

`AgentExecutionTrace` records Microsoft chat-client audit records through an
injected backend sink. These are correlated with session, frame, and work item
ids.

`DebugStepThrough` combines agent execution trace with deterministic debug dump
hooks. It returns pauses between committed runtime turns.

## Session Start Contract

When starting a workflow session, the backend should pass the selected mode
into:

```csharp
new StartSessionRequest(
    sessionId,
    initialUserQuery,
    initialNodes,
    initialEdges,
    initialWorkItems,
    auditMode)
```

For HTTP APIs, prefer a JSON field like:

```json
{
  "prompt": "Create a workflow...",
  "auditMode": "DebugStepThrough"
}
```

The frontend should treat the mode as a session property, not a transient UI
toggle. Changing mode mid-session should be a separate backend feature later.

## Runtime Statuses

The runtime can now return:

```csharp
RuntimeRunStatus.DebugPaused
```

UI behavior:

- `NoOpenWork`: show completed/current projection.
- `WaitingForUser`: show the current interaction spec/form/options.
- `DebugPaused`: show debug dumps and a `Continue` action.
- `ArtifactRejected`, `BlockedNoFrame`, `BlockedNoActor`, `MaxTurnsReached`:
  show error/status panels with trace context.

`DebugPaused` means the runtime has safely committed the current frame turn and
persisted/readied debug artifacts. It does not mean the user-facing workflow is
waiting for a model choice. The UI should render the debug panel and offer a
continue button that calls the backend resume/run endpoint again.

If the paused turn created a user interaction, the next continue call should
return `WaitingForUser`.

## Debug Dump Patches

Debug dumps are emitted as read-model patches:

```csharp
new ReadModelPatch(
    new ReadModelKey("debug.json_dumps", sessionId),
    "append",
    payloadJson,
    causes)
```

The frontend should look for:

```text
patch.key.name == "debug.json_dumps"
patch.operation == "append"
```

`payloadJson` is JSON and should be parsed/rendered as a collapsible JSON tree.
Do not render it as one giant string unless parsing fails.

Current payload shape:

```json
{
  "dumpId": "session:revision:phase:frame",
  "phase": "BeforeFrameDispatch",
  "access": "ReadOnly",
  "session": {},
  "workItem": {},
  "frame": {},
  "artifact": {},
  "interactionSpec": {},
  "submission": {},
  "stateEvent": {},
  "graph": {},
  "trace": [],
  "boundaryPayload": {
    "kind": "actor_output",
    "json": "{}"
  }
}
```

Important phases now include:

- `BeforeFrameDispatch`
- `AfterActorOutputReceived`
- `AfterOutputValidation`
- `AfterArtifactValidated`
- `BeforeReduction`
- `AfterReduction`
- `BeforeFlow`
- `AfterFlow`
- `AfterTraceCommitted`

`boundaryPayload.kind` is present for direct boundary captures such as
`actor_output`, `output_validation`, and `flow_result`.

## Agent Execution Trace

When `AgentExecutionTrace` or `DebugStepThrough` is selected, the Microsoft
chat-client adapter can emit `MicrosoftChatClientAuditRecord` entries through a
backend sink.

Record fields:

```csharp
public sealed record MicrosoftChatClientAuditRecord(
    string SessionId,
    string FrameId,
    string FrameDefinitionId,
    string WorkItemId,
    string WorkItemKind,
    WorkflowAuditMode AuditMode,
    string RequestJson,
    string ResponseJson,
    bool SensitiveDataIncluded,
    DateTimeOffset CreatedAt);
```

Frontend display suggestion:

- separate `Agent trace` tab/panel from `Framework debug`
- group by `frameDefinitionId` and `workItemId`
- show request/response JSON trees
- visibly mark when `SensitiveDataIncluded == false`

For privacy, do not assume prompts/responses are always present. In redacted
mode, text fields are `null` and length/metadata fields may still be present.

Backend hosts can persist these records with `InMemoryMicrosoftChatClientAuditSink`
or a custom sink, fan out with `CompositeMicrosoftChatClientAuditSink`, and emit
OpenTelemetry-compatible activities through
`ActivitySourceMicrosoftChatClientAuditSink`. The ActivitySource sink adds
session/frame/work-item correlation tags and only includes request/response JSON
when `MicrosoftChatClientActivityAuditSinkOptions.IncludeJsonPayloads` is set.

## Visual Layout Suggestion

For workflow authoring/debug mode:

- top/start area: audit mode segmented control
- main interaction area: normal option/form/interaction spec UI
- right or lower panel: `Debug timeline`
- debug timeline item: phase, frame id, work item kind, timestamp/revision
- detail drawer: parsed JSON dump
- footer/action: `Continue` when runtime status is `DebugPaused`

Keep the model/user workflow UI separate from debug instrumentation. Debug mode
must not look like the model is asking the user a question.

## Backend Notes For The UI Agent

Current framework changes are in:

- `CapabilityFrame.Framework.Abstractions`
- `CapabilityFrame.Framework.Runtime`
- `CapabilityFrame.Framework.Core`
- `CapabilityFrame.Framework.Microsoft`
- `CapabilityFrame.Framework.Authoring`

The workflow-studio API currently accepts `auditMode` on:

- `POST /sessions`
- `POST /local-deployments/{deploymentId}/sessions`

Accepted values:

- `ResultGraphOnly`
- `AgentExecutionTrace`
- `DebugStepThrough`
- aliases: `letitrip`, `audit`, `debug`

Session responses return the persisted `auditMode`, and `status` can now surface
`DebugPaused` when a compiled debug hook pauses the runtime.

Continue a paused run with:

- `POST /sessions/{sessionId}/continue?maxTurns=1`
- `POST /local-deployments/{deploymentId}/sessions/{sessionId}/continue?maxTurns=1`

The workflow-studio API still needs endpoint/DTO surfacing for:

- exposing read-model patches where `key.name == "debug.json_dumps"`
- optionally listing Microsoft chat audit records by session

The UI should be written so these fields can be passed through without
requiring a new visual architecture.
