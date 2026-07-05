# Implementation Plan

This plan extracts the current proof harness into an authorable framework while keeping the existing product loop working.

Terminology note: the source product proves the framework through a planning
domain, but the framework effect is traceable model-mediated work. Canonical
terms live in [Definitions](definitions.md). Mentions of travel, booking, and
itinerary below are migration proof examples or domain-pack examples, not kernel
concepts.

## Stage 0: Repository Baseline

Goal: create an isolated framework workspace.

Deliverables:

- git repo initialized with commit signing disabled,
- design doc,
- implementation plan,
- README with invariant,
- no code copied from the harness yet.

Definition of done:

- repo exists independently of `capability-gated-planning-harness`,
- docs describe the framework target and migration proof policy,
- initial commit exists.

## Stage 1: Abstractions Project Skeleton

Goal: create the compile-time home for framework contracts without moving runtime behavior.

Projects:

```text
src/
  CapabilityFrame.Framework.Abstractions/
  CapabilityFrame.Framework.Core/
tests/
  CapabilityFrame.Framework.Tests/
```

Initial contracts:

- durable graph envelopes,
- typed payload interfaces,
- frame output interfaces,
- frame definition interfaces,
- reducer batch types,
- frame flow rule interfaces,
- registry interfaces.

Definition of done:

- solution builds,
- tests run,
- no domain pack exists yet,
- no dependency from abstractions to runtime/providers/UI.

Migration proof:

- none yet. This stage only creates compile-time vocabulary.

## Stage 2: Typed Graph Payload Helpers

Goal: prove application authors can use typed graph payloads while persistence remains JSON.

Implement:

- `IGraphPayload`,
- `TypedNode<TPayload>`,
- payload serialization/deserialization service,
- `GraphReader.Of<TPayload>()`,
- `ReducerBatch.AddNode<TPayload>()`.

Migrate from current harness:

- `OpenQuestion` payload,
- `TimeWindow` fact payload,
- `Candidate` payload subset,
- `ContinuityLink` payload.

Definition of done:

- tests can query accepted time windows without manual JSON parsing,
- tests can create an open question through typed batch helpers,
- raw graph envelopes still store JSON.

Why this first:

- it reduces risk before frame extraction,
- it gives frame definitions a clean context API,
- it avoids designing typed frames over untyped graph access.

## Stage 3: First Frame Definition - ClarifyMissingIntent

Goal: prove an existing frame can be authored outside the runtime.

Create:

```csharp
ClarifyMissingIntentFrame
    : CapabilityFrameDefinition<MissingIntentContext, InteractionSpecOutput>
```

Frame owns:

- actor selection,
- manifest,
- output contract,
- context builder,
- prompts,
- reduction into stored interaction spec.

Runtime still owns:

- agenda loop,
- model dispatch,
- artifact persistence,
- interaction persistence,
- user submission parsing.

Migrate from current harness:

- `PresentMissingIntentInteractionAsync`,
- `MissingIntentInteractionUserPrompt`,
- missing-intent local context building.

Definition of done:

- current missing dates/freeform behavior works through frame registry,
- regression proves `questionNodeId`/freeform submission unblocks dependent work,
- runtime no longer hardcodes missing-intent frame construction.

## Stage 4: Typed Output Contracts

Goal: model output validation becomes frame-specific and typed.

Implement:

- `OutputContract<TOutput>`,
- `IOutputValidator<TOutput>`,
- `ValidatedArtifact<TOutput>`,
- raw/normalized JSON conversion.

Migrate:

- `InteractionSpecOutput`,
- `CandidateSetOutput`,
- `CommitmentReadinessOutput`.

Definition of done:

- `ClarifyMissingIntentFrame` reducer receives `ValidatedArtifact<InteractionSpecOutput>`,
- invalid primitive output still surfaces as artifact validation failure,
- raw model JSON is still persisted.

## Stage 4.5: Runtime Builder And Composition Slice

Goal: prove the framework can be configured like a normal .NET library before
the full turn loop is implemented.

Implemented:

- `CapabilityFrame.Framework.Runtime` project,
- `CapabilityFrameRuntime.CreateBuilder()`,
- `ICapabilityFrameBuilder.Build()`,
- `UseInMemoryStores()`,
- frame registration,
- flow rule registration,
- trace hook registration,
- runtime hook registration,
- read model materializer registration,
- module registration,
- `IServiceCollection.AddCapabilityFrameRuntime(...)`,
- build-time validation for duplicate ids and missing store configuration.

Smoke test:

- non-travel `EchoFrameDefinition`,
- no-op flow rule,
- trace hook,
- runtime hook,
- read model materializer,
- direct builder path,
- DI path.

Definition of done:

- solution builds,
- smoke tests pass,
- the runtime descriptor exposes frozen registrations,
- no product-domain code is required to compose a runtime.

## Stage 5: ResearchCandidateSet Frame

Goal: prove a model research frame can be authored as a frame definition.

Create:

```csharp
ResearchCandidateSetFrame
    : CapabilityFrameDefinition<ResearchCandidateSetContext, CandidateSetOutput>
```

Frame owns:

- research local context,
- research model actor,
- search provider access policy,
- candidate set prompt,
- candidate set output contract,
- reducer for candidate set/evidence nodes.

Migrate from current harness:

- `RunResearchCandidateSetAsync`,
- `ApplyCandidateSetProposal`,
- `BuildResearchLocalContext`,
- `CandidateSetSystemInstructions`,
- `CandidateSetUserPrompt`.

Definition of done:

- candidate set tests pass,
- option rejection context still works,
- bookable candidates can still be stored when output contract allows them,
- runtime dispatches this through registry.

## Stage 6: Candidate Selection Interaction Frame

Goal: split "research output" from "user-visible option surface" as separate authorable frames.

Create:

```csharp
CandidateSelectionFrame
    : CapabilityFrameDefinition<CandidateSelectionContext, InteractionSpecOutput>
```

Migrate:

- `PresentCandidateSelectionInteractionAsync`,
- `BuildCandidateSelectionLocalContext`,
- `CandidateSelectionUserPrompt`.

Definition of done:

- candidate selection interaction is generated through frame registry,
- option-set checkpoint actions remain supplied by context,
- continuity links can be summarized without raw domain jargon.

## Stage 7: Frame Flow Router

Goal: extract frame alignment and transition policy out of reducers.

Implement:

- `FrameFlowContext`,
- `FrameFlowIntent`,
- `FrameFlowDecision`,
- `IFrameFlowRule`,
- ordered flow rule registry.

Initial rules:

- `MissingTimeWindowBeforeContinuationRule`,
- `MissingContinuityContextBeforeCommitmentRule`,
- `ConcreteContinuityBeforeCommitmentRule`,
- `ReadModelNeedsAdditionalWorkRule`,
- `SideEffectRequiresCompleteTermsRule`,
- `FollowUpResearchTaskRule`,
- `ReadyForReadModelRule`.

Migrate from current harness:

- readiness guard logic inside `ApplyCommitmentReadinessAssessment`,
- follow-up research materialization,
- missing question materialization,
- bookable fallback research.

Definition of done:

- commitment readiness reducer records model recommendation and rationale,
- router decides which work item opens next,
- model cannot bypass flow guards,
- continuity regression still passes.

## Stage 8: AssessCommitmentReadiness Frame

Goal: make the model classification frame small and generic.

Create:

```csharp
AssessCommitmentReadinessFrame
    : CapabilityFrameDefinition<CommitmentReadinessContext, CommitmentReadinessOutput>
```

Frame owns:

- selected candidate context,
- ready bookable context,
- readiness prompt,
- readiness output validation.

Frame does not own:

- time-window guard,
- continuity guard,
- read-model guard,
- bookable-preparation guard.

Those belong to frame flow rules.

Definition of done:

- readiness frame only emits typed recommendation,
- flow router handles next-frame/work-item decisions,
- tests prove guards run after typed model output.

## Stage 9: Read Model Materializers

Goal: make derived views extensible without domain leakage.

Implement:

- `IReadModelMaterializer<TPayload>`,
- `ReadModelMaterializationContext`,
- `ReadModelBlockDraft`,
- `ReadModelIssueDraft`.

Kernel materializers:

- `ContinuityLinkMaterializer`,
- `ScheduledBlockMaterializer`,
- `OpenGapMaterializer`,
- `ConflictMaterializer`.

Domain pack materializers:

- travel route leg adapter maps route-specific payloads into continuity links,
- mock booking adapter maps confirmed bookables into scheduled blocks.

Migrate:

- continuity read model code,
- initial itinerary block read model code where it is generic enough to extract.

Definition of done:

- route/travel aliases are not required by kernel,
- read model refresh uses registered materializers,
- read models remain read-only.

## Stage 10: Domain Pack Extraction

Goal: separate proof domain behavior from the framework.

Create:

```text
src/
  CapabilityFrame.Domain.TravelDemo/
  CapabilityFrame.Domain.MockBooking/
```

Travel demo pack may register:

- travel arrival context question helpers,
- route leg alias parser,
- locality/travel feasibility rules,
- openrouteservice adapter,
- travel-specific prompts or prompt fragments.

Mock booking pack may register:

- bookable payload types,
- confirmation frame,
- mock booking provider,
- booking read model materializer.

Definition of done:

- framework kernel builds without travel demo pack,
- a non-travel toy domain can run through initial intent -> research -> selection -> derived read model using the same core machinery.

## Stage 11: Validator Decomposition

Goal: split the monolithic output/interaction/submission validator.

Implement:

- output validators per `IFrameOutput`,
- primitive validators per interaction primitive,
- submission parsers per primitive,
- shared markup/content safety guard.

Migrate:

- `InteractionSpecOutputValidator`,
- `CandidateSetOutputValidator`,
- `CommitmentReadinessOutputValidator`,
- `OptionSetCheckpointSubmissionParser`,
- `DateRangeSubmissionParser`,
- `FreeformTextSubmissionParser`,
- `ConfirmBookableSubmissionParser`.

Definition of done:

- adding a primitive does not require editing a monolithic validator switch,
- tests cover invalid markup, invalid options, stale submissions, missing bookable terms.

## Stage 12: Authority Policy DSL, Delayed

Goal: make authority boundaries authorable only after frame/routing abstractions are stable.

Possible API:

```csharp
Authority.For<TPayload>()
    .ModelMayPropose()
    .UserMustSelectBeforeAccepted();

Authority.For<TPayload>()
    .ProviderMayCreate()
    .UserMustConfirm();
```

Do not start here.

Acceptance criteria before starting:

- at least three frames are authored through definitions,
- at least four flow rules are extracted,
- at least one domain pack exists,
- typed graph helpers are in normal use.

## Recommended First Coding Milestone

The first real coding milestone should be:

```text
Typed graph helpers + ClarifyMissingIntentFrame
```

Reason:

- it is small,
- it is representative,
- it touches context building, prompt output, interaction spec validation, and user submission reduction,
- it already exposed a real bug in the current runtime,
- it proves whether frame authoring can reduce runtime complexity.

## Risks

### Risk: Framework Cosplay

Mitigation: no abstraction accepted without a migration proof.

### Risk: Type Safety Fights JSON Durability

Mitigation: typed payloads are authoring helpers over JSON envelopes, not a replacement for durable payload storage.

### Risk: Domain Leakage

Mitigation: use continuity, scheduled blocks, confirmation boundaries, and conflicts as kernel concepts. Keep travel/hotel/route/gym terms in domain packs.

### Risk: Runtime Split Creates Hidden Coupling

Mitigation: frame definitions must declare all dependencies through constructor injection or explicit context services.

### Risk: Authority DSL Overdesign

Mitigation: delay authority DSL until reducers and flow rules prove the pressure points.

## Success Criteria

The framework extraction is succeeding when:

- adding a new capability frame does not require editing `HarnessRuntime`,
- output validation is owned by typed contracts,
- reducers return batches instead of mutating state directly,
- frame flow rules decide next frames from dynamic state,
- domain packs can be enabled or disabled,
- a second non-travel domain can use the same core loop,
- tests can assert traces without peeking into giant runtime internals.
