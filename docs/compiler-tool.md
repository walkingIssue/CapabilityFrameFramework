# Capability Frame Compiler Tool

The compiler tool turns declarative workflow YAML into deterministic source
artifacts that a normal .NET project can compile, inspect, commit, and register
through DI.

It is intentionally a source generator style tool, not a dynamic runtime loader.
The authoring surface can be model-assisted and iterative; the deployed runtime
should usually be compiled, versioned, and boring.

## Command

During local development run the project directly:

```powershell
dotnet run --project src\CapabilityFrame.Framework.Tool\CapabilityFrame.Framework.Tool.csproj -- `
  compile `
  --input workflows\support.workflow.yaml `
  --out src\Support.Api\Generated\SupportWorkflow `
  --namespace Support.Api.Generated.SupportWorkflow `
  --clean
```

Once packaged as a local or NuGet tool the command name is:

```powershell
capability-frame compile `
  --input workflows\support.workflow.yaml `
  --out src\Support.Api\Generated\SupportWorkflow `
  --namespace Support.Api.Generated.SupportWorkflow `
  --clean
```

Required options:

- `--input`, `-i`: root YAML module/workflow file.
- `--out`, `-o`: generated source output directory.

Useful options:

- `--variant all|runtime|debug`: emit both variants, or only one. Default:
  `all`.
- `--assembly <path>`: load an assembly so the compiler can bind
  hand-written C# frame, reducer, hook, validator, materializer, actor, or flow
  types. Repeatable.
- `--namespace <name>` or `--registration-namespace <name>`: namespace for the
  generated builder registration extension.
- `--registration-class <name>`: generated registration extension class name.
- `--no-registration`: emit frame/tool source files and manifest only.
- `--manifest <path>`: generated manifest path. Default:
  `<out>/capability-frame.generated.json`.
- `--clean`: delete files listed in the previous generated manifest before
  writing the new output.
- `--fail-on-warning`: fail if authoring diagnostics contain warnings.
- `--dry-run`: compile and report without writing files.

## What It Does

`capability-frame compile` uses the same `CapabilityModuleYamlCompiler` that
applications can call in-process. The CLI does not own a second compiler path.

The tool:

1. Loads the root YAML file.
2. Resolves local `$ref` references.
3. Validates known interaction primitives, declared tools, frame components,
   deployment metadata, scheduling metadata, and type-bound registrations.
4. Emits generated C# frame/tool/debug source files from declarative frame and
   tool components.
5. Emits a generated builder registration extension.
6. Writes a `capability-frame.generated.json` manifest with bundle hash,
   source file list, frame/tool/primitive summaries, and diagnostics.

The tool does not:

- compile the generated source into an assembly,
- dynamically load generated assemblies,
- register provider keys or inference clients,
- create stores, databases, users, tenants, or product DTOs,
- execute workflows,
- make reducer, hook, validator, or flow-rule logic from arbitrary YAML scripts.

That boundary is deliberate. Generated files should enter the host application
as ordinary source files and compile through the normal .NET build.

## Expected YAML Shape

YAML is a declarative workflow/module contract. It can define reusable prompt
layers, interaction primitives, model-callable tool components, frame
components, deployment entry points, and scheduled initial work items.

Minimal generated frame example:

```yaml
module:
  id: support.workflow

tools:
  - name: BuildSupportPriorityCheckpoint
    className: BuildSupportPriorityCheckpointTool
    namespace: Support.Generated.Tools
    description: Builds the support priority checkpoint primitive.
    skillRef: ./skills/support-priority.yaml
    bindingType: Support.Tools.SupportPriorityCheckpointBinder

frames:
  - id: support.triage
    className: SupportTriageFrame
    namespace: Support.Generated.Frames
    workItemKind: support.triage
    actor: SmallModel
    providerAccess: None
    risk: LowRiskWork
    tools:
      - BuildSupportPriorityCheckpoint
    allowedPrimitives:
      - ExplanationText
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
  entryGoal: Choose the first support priority checkpoint.
```

Generated-frame YAML should own:

- frame id and work item kind,
- frame class name and namespace,
- actor kind,
- provider access and risk policy,
- prompt stack or prompt templates,
- allowed tools and UI primitives,
- output contract metadata,
- transition policy,
- initial deployment work items and scheduling metadata.

Hand-written C# should own:

- reducers that mutate canonical graph state,
- flow rules with real routing logic,
- validators with domain or policy checks,
- hooks with side effects or custom read/write behavior,
- read model materializers,
- provider/inference client implementations,
- application DTOs and API endpoints.

## YAML Field Reference

The current compiler understands these top-level sections:

- `module`: workflow/module metadata. `module.id` is the stable module id used
  for bundle metadata, generated debug hook naming, and default namespaces.
- `interactionPrimitives`: model-callable UI surface definitions. Items can be
  scalar built-in primitive names or mappings with `name`, `renderer`,
  `toolName`, `description`, `paramsSchema`, `previewParams`, and
  `surroundingStructure`.
- `tools`: model-visible tool component declarations with `name`, `className`,
  `namespace`, `description`, optional `skillRef`, and optional `bindingType`.
- `frames`: either hand-written frame registrations using `definitionType`, or
  declarative frame components using the fields below.
- `flowRules`, `traceHooks`, `runtimeHooks`, `readModelMaterializers`,
  `actors`, `outputValidators`, `interactionSubmissionReducers`: type-bound
  registrations using `type`.
- `deployment`: initial entry metadata and optional scheduled work items.

Declarative frame component fields:

- `id`: stable frame id.
- `className`: generated C# frame class name.
- `namespace`: generated C# frame namespace.
- `workItemKind`: work item kind claimed by the frame.
- `actor`: framework actor kind, for example `SmallModel`, `StrongModel`, or
  `Harness`.
- `providerAccess`: provider access policy. Defaults to the compiler/runtime
  default when omitted.
- `risk`: risk policy. Defaults to the compiler/runtime default when omitted.
- `tools`: names declared in the top-level `tools` section.
- `allowedPrimitives`: built-in or declared primitive names the frame may emit.
- `prompt.system` and `prompt.user`: direct prompt templates.
- `prompt.stack`: ordered prompt layer list, commonly using local `$ref`.
- `output.type`: output type. Generated frame components currently support
  `InteractionSpecOutput`.
- `output.artifactKind`: artifact kind stored on model artifacts.
- `output.requiresStoredInteractionSpec`: whether the reducer stores an
  interaction spec from the frame output.
- `output.locksSideEffectPayload`: whether the output contract should lock the
  side-effect payload.
- `transition.mayReduce`: whether a valid artifact can enter reducer handling.
- `transition.requiresUserInteraction`: whether the frame opens a user
  interaction boundary.
- `transition.closesFrameOnValidArtifact`: whether the frame closes after a
  valid artifact.

Prompt layer fields:

- `layer`: human-readable layer id such as `L5Kernel`, `L3Duty`, or
  `L0UserInterjection`.
- `role`: `system` by default, or `user` for user-facing/current-turn layers.
- `text`: literal layer text.
- `includeTools`: injects a tool catalog summary into the layer.
- `includePrimitiveCatalog`: injects allowed interaction primitive names.
- `includeOutputContract`: injects output contract metadata.

The compiler collapses prompt layers into one `PromptSpec.SystemInstructions`
and one `PromptSpec.UserPrompt`. It also preserves the individual
`CompiledPromptLayerDefinition` entries for inspection and authoring surfaces.

Deployment fields:

- `deployment.entryFrameId`: default first frame id.
- `deployment.entryWorkItemKind`: default first work item kind.
- `deployment.entryGoal`: default first work item goal.
- `deployment.workItems`: explicit initial work items. If present, this
  replaces the single default entry item.

Scheduled deployment work item fields:

- `id`: stable work item id.
- `workItemKind` or `kind`: claimed work item kind.
- `goal`: work item goal.
- `dependsOnNodeIds`: graph node dependency ids.
- `schedule.groupId`: logical parallel/async group id.
- `schedule.epochId`: generation/batch id for reconstructing fan-out/fan-in.
- `schedule.laneId`: UI/runtime lane id.
- `schedule.dependsOnWorkItemIds`: work-item dependency ids.
- `schedule.executionKind`: `Foreground`, `Background`, or `LongHorizon`.
- `schedule.joinPolicy`: `All`, `Any`, or `Quorum`.
- `schedule.dependencyQuorum`: positive integer used by `Quorum`.
- `schedule.parentWorkItemId`: optional parent work item id.
- `schedule.reductionMode`: `Immediate` or `DeferredToBarrier`.

Local `$ref` values can be used anywhere the YAML parser sees a mapping with
only `$ref`, for example:

```yaml
prompt:
  stack:
    - $ref: ./prompts.yaml#/layers/0
    - $ref: ./prompts.yaml#/layers/1
```

## Generated Output Shape

For one frame named `SupportTriageFrame` and one tool named
`BuildSupportPriorityCheckpointTool`, the default `all` variant writes:

```text
Generated/
  Frames/
    SupportTriageFrame.cs
  Tools/
    BuildSupportPriorityCheckpointTool.cs
  Debug/
    Frames/
      SupportTriageFrameDebug.cs
    Tools/
      BuildSupportPriorityCheckpointToolDebug.cs
    Hooks/
      SupportWorkflowDebugJsonDumpHook.cs
  Registration/
    SupportWorkflowRegistration.cs
  capability-frame.generated.json
```

The registration extension is ordinary builder code:

```csharp
builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddSupportWorkflow()
        .AddInferenceProviderActor();
});
```

For the debug variant:

```csharp
builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseInMemoryStores()
        .AddSupportWorkflowDebug()
        .AddInferenceProviderActor();
});
```

The generated registration extension only registers generated frames and the
generated debug dump hook. If the YAML references hand-written reducers, hooks,
validators, actors, materializers, or flow rules, the host app still registers
or binds those concrete C# types explicitly.

## Provider And Store Boundary

Provider configuration belongs to the host application:

```csharp
builder.Services.Configure<OpenAiOptions>(
    builder.Configuration.GetSection("OpenAi"));
builder.Services.AddSingleton<IInferenceProvider, OpenAiResponsesInferenceProvider>();

builder.Services.AddCapabilityFrameRuntime(framework =>
{
    framework
        .UseSqlServerStores(connectionString)
        .AddSupportWorkflow()
        .AddInferenceProviderActor();
});
```

Generated workflow source should never contain:

- API keys,
- connection strings,
- provider account names,
- tenant IDs,
- user IDs,
- local absolute paths that must work in production.

The generated source declares workflow semantics. The host app supplies runtime
infrastructure.

## Do

- Keep generated output under a clearly named folder such as
  `src/MyApp/Generated/<WorkflowName>`.
- Commit generated source and the manifest when you want reproducible runtime
  builds.
- Use `$ref` to share prompt layers, primitive definitions, and tool component
  declarations.
- Use `--assembly` when the YAML binds to already-built C# reducers, hooks,
  validators, flow rules, actors, materializers, or frame types.
- Use `--variant runtime` for normal deployable source when debug artifacts are
  not needed.
- Use `--variant debug` or `all` when the UI needs step-through debug hooks.
- Treat `capability-frame.generated.json` as the audit index for what the tool
  wrote.

## Do Not

- Do not put deterministic reducer logic into YAML in v1. Reference C# reducer
  classes instead.
- Do not let generated source configure inference providers, secrets, stores,
  or tenant policy.
- Do not point `--out` at a folder full of hand-authored files unless the
  generated subpaths are intentionally reserved for generated output.
- Do not use `--clean` without keeping the generated manifest. Clean only
  removes files listed in the previous manifest.
- Do not assume the CLI dynamically deploys a workflow. It writes source; the
  host project compiles and registers that source.
- Do not rely on chat history as workflow memory. Generated frames still run
  inside the framework invariant: graph, trace, and selected frame context are
  canonical memory.

## Current Limitations

- Generated frame components currently target `InteractionSpecOutput`.
  Arbitrary typed model outputs still need hand-written frame/output/reducer
  classes or a future typed-output generation slice.
- The registration extension covers generated frames and the generated debug
  hook. It does not infer application-specific reducers, flow rules,
  materializers, provider actors, stores, or DTO adapters.
- Source paths in diagnostics come from the compiler's current YAML node
  locations. More precise source mapping for deeply nested `$ref` expansions is
  still an authoring-quality improvement.
- There is no MSBuild integration yet. The CLI is the source of truth; a future
  MSBuild target should call the same compiler library instead of adding a new
  compiler path.
