using CapabilityFrame.Framework.Authoring;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Runtime;

namespace CapabilityFrame.Framework.Tests;

public sealed class CapabilityModuleYamlCompilerTests
{
    [Fact]
    public void CompileFile_ResolvesRefsAndRegistersTypes()
    {
        using var temp = new TempDefinitionDirectory();
        temp.Write("frames.yaml", $$"""
        frames:
          - definitionType: {{typeof(EchoFrameDefinition).FullName}}
            allowedPrimitives:
              - FreeformText
        """);
        var root = temp.Write("module.yaml", $$"""
        module:
          id: smoke
        frames:
          - $ref: ./frames.yaml#/frames/0
        interactionSubmissionReducers:
          - type: {{typeof(CaptureAnswerSubmissionReducer).FullName}}
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(EchoFrameDefinition).Assembly]
            });
        var runtime = CapabilityFrameRuntime
            .CreateBuilder()
            .UseInMemoryStores()
            .AddCompiledModule(module)
            .Build();

        Assert.True(module.IsValid);
        Assert.Equal("smoke", module.Bundle.ModuleId);
        Assert.Equal("EchoWork", Assert.Single(runtime.Descriptor.Frames).WorkItemKind);
        Assert.Equal("capture_answer", Assert.Single(runtime.Descriptor.InteractionSubmissionReducers).Id);
    }

    [Fact]
    public void CompileFile_ReportsRefCycles()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("a.yaml", """
        $ref: ./b.yaml#/value
        """);
        temp.Write("b.yaml", """
        value:
          $ref: ./a.yaml#/
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(root);

        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "ref_cycle");
        Assert.False(module.IsValid);
    }

    [Fact]
    public void CompileFile_ReadsCustomPrimitiveDefinitionsAndAllowsFrameUsage()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: primitive-catalog
        interactionPrimitives:
          - name: EvidenceReviewCards
            renderer: CandidateCards
            toolName: BuildEvidenceReviewCards
            description: Static cards for article evidence review.
            paramsSchema:
              type: object
              required:
                - candidates
              properties:
                candidates:
                  type: array
            previewParams:
              label: Review evidence
              candidates:
                - id: article_1
                  label: Article summary
                  description: Key method and evidence quality.
            surroundingStructure:
              submission:
                action: select_candidate
                field: candidateId
        frames:
          - definitionType: {{typeof(EchoFrameDefinition).FullName}}
            allowedPrimitives:
              - EvidenceReviewCards
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(EchoFrameDefinition).Assembly]
            });

        var primitive = Assert.Single(module.InteractionPrimitives);
        Assert.True(module.IsValid);
        Assert.Equal("EvidenceReviewCards", primitive.Name);
        Assert.Equal("CandidateCards", primitive.Renderer);
        Assert.Equal("BuildEvidenceReviewCards", primitive.ToolName);
        Assert.Contains("\"candidates\"", primitive.ParamsSchemaJson);
        Assert.DoesNotContain(module.Diagnostics, diagnostic => diagnostic.Code == "unknown_interaction_primitive");
    }

    [Fact]
    public void CompileFile_ReadsDeploymentEntryMetadata()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: entry-metadata
        deployment:
          entryFrameId: echo
          entryGoal: Ask the first runtime question.
        frames:
          - definitionType: {{typeof(EchoFrameDefinition).FullName}}
            allowedPrimitives:
              - FreeformText
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(EchoFrameDefinition).Assembly]
            });

        Assert.True(module.IsValid);
        Assert.Equal("echo", module.Deployment.EntryFrameId);
        Assert.Equal("EchoWork", module.Deployment.EntryWorkItemKind);
        Assert.Equal("Ask the first runtime question.", module.Deployment.EntryGoal);
    }

    [Fact]
    public void CompileFile_ReadsDeclarativeFrameComponentsAndEmitsSourceFiles()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", """
        module:
          id: support.workflow
        interactionPrimitives:
          - name: SupportPriorityCheckpoint
            renderer: OptionSetCheckpoint
            toolName: BuildSupportPriorityCheckpoint
            description: Static priority choice rendered as a checkpoint.
            paramsSchema:
              type: object
              required:
                - options
              properties:
                options:
                  type: array
            previewParams:
              options:
                - id: urgent
                  label: Urgent
                  description: Needs human attention today.
            surroundingStructure:
              submission:
                action: select_priority
                field: priorityId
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
            providerAccess: None
            risk: LowRiskWork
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
              locksSideEffectPayload: false
            transition:
              mayReduce: true
              requiresUserInteraction: true
              closesFrameOnValidArtifact: false
        deployment:
          entryFrameId: support.triage
          entryGoal: Choose the first support priority checkpoint.
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(root);

        Assert.True(module.IsValid);
        Assert.Equal("support.triage", module.Deployment.EntryFrameId);
        Assert.Equal("support.triage", module.Deployment.EntryWorkItemKind);

        var tool = Assert.Single(module.ToolComponents);
        Assert.Equal("BuildSupportPriorityCheckpoint", tool.Name);
        Assert.Equal("./skills/support-priority.yaml", tool.SkillRef);
        Assert.Equal("Support.Workflow.Tools.SupportPriorityCheckpointBinder", tool.BindingType);

        var frame = Assert.Single(module.FrameComponents);
        Assert.Equal("SupportTriageFrame", frame.ClassName);
        Assert.Equal("SupportPriorityInteraction", frame.ArtifactKind);
        Assert.Contains("{{goal}}", frame.UserPrompt);
        Assert.Equal("BuildSupportPriorityCheckpoint", Assert.Single(frame.ToolNames));

        var sourceByPath = module.GeneratedSourceFiles.ToDictionary(file => file.RelativePath, StringComparer.Ordinal);
        Assert.Contains("Tools/BuildSupportPriorityCheckpointTool.cs", sourceByPath.Keys);
        Assert.Contains("Frames/SupportTriageFrame.cs", sourceByPath.Keys);
        Assert.Contains("Debug/Tools/BuildSupportPriorityCheckpointToolDebug.cs", sourceByPath.Keys);
        Assert.Contains("Debug/Frames/SupportTriageFrameDebug.cs", sourceByPath.Keys);
        Assert.Contains("Debug/Hooks/SupportWorkflowDebugJsonDumpHook.cs", sourceByPath.Keys);
        Assert.Contains("public static class BuildSupportPriorityCheckpointTool", sourceByPath["Tools/BuildSupportPriorityCheckpointTool.cs"].Contents);
        Assert.Contains("public const string SkillRef = \"./skills/support-priority.yaml\";", sourceByPath["Tools/BuildSupportPriorityCheckpointTool.cs"].Contents);
        Assert.Contains("public sealed class SupportTriageFrame : CapabilityFrameDefinition<SupportTriageFrameContext, InteractionSpecOutput>", sourceByPath["Frames/SupportTriageFrame.cs"].Contents);
        Assert.Contains("new ModelToolCapability(BuildSupportPriorityCheckpointTool.Name)", sourceByPath["Frames/SupportTriageFrame.cs"].Contents);
        Assert.Contains(".Replace(\"{{goal}}\", context.Goal", sourceByPath["Frames/SupportTriageFrame.cs"].Contents);
        Assert.Equal("runtime", sourceByPath["Frames/SupportTriageFrame.cs"].WorkflowVariant);
        Assert.Equal("debug", sourceByPath["Debug/Frames/SupportTriageFrameDebug.cs"].WorkflowVariant);
        Assert.Contains("public sealed class SupportTriageFrameDebug : CapabilityFrameDefinition<SupportTriageFrameDebugContext, InteractionSpecOutput>", sourceByPath["Debug/Frames/SupportTriageFrameDebug.cs"].Contents);
        Assert.Contains("namespace Generated.Support.Frames.Debug;", sourceByPath["Debug/Frames/SupportTriageFrameDebug.cs"].Contents);
        Assert.Contains("public override string Id => \"support.triage.debug\";", sourceByPath["Debug/Frames/SupportTriageFrameDebug.cs"].Contents);
        Assert.DoesNotContain("[PromptLayer:L6DebugWorkflow]", sourceByPath["Debug/Frames/SupportTriageFrameDebug.cs"].Contents);
        Assert.Contains("public sealed class SupportWorkflowDebugJsonDumpHook : DebugJsonDumpRuntimeHook", sourceByPath["Debug/Hooks/SupportWorkflowDebugJsonDumpHook.cs"].Contents);
    }

    [Fact]
    public void CompileFile_ReportsUndeclaredDeclarativeFrameTool()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", """
        module:
          id: broken.component.workflow
        frames:
          - id: support.triage
            workItemKind: support.triage
            tools:
              - MissingTool
            allowedPrimitives:
              - ExplanationText
            prompt:
              system: Return one explanation.
              user: "{{goal}}"
        deployment:
          entryFrameId: support.triage
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(root);

        Assert.False(module.IsValid);
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "frame_tool_not_declared");
    }

    [Fact]
    public void CompileFile_CollapsesRefPromptStackForCodingAgentWorkflow()
    {
        using var temp = new TempDefinitionDirectory();
        temp.Write("prompts.yaml", """
        layers:
          - layer: L5Kernel
            text: |
              You are operating inside a capability-frame runtime.
              Emit only the contracted artifact; never mutate state directly.
          - layer: L4World
            text: |
              This workflow helps a coding agent turn vague repository work into an auditable implementation path.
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
              Initial session prompt: {{initialUserQuery}}
        """);
        var root = temp.Write("module.yaml", """
        module:
          id: coding.agent.workflow
        interactionPrimitives:
          - name: CodingTaskDirectionCards
            renderer: CandidateCards
            toolName: BuildCodingTaskDirectionCards
            description: Direction cards for a coding-agent workflow.
            paramsSchema:
              type: object
              required:
                - options
              properties:
                options:
                  type: array
            previewParams:
              options:
                - id: narrow_fix
                  label: Narrow fix
                  description: Make the smallest implementation change.
            surroundingStructure:
              submission:
                action: choose_direction
                field: directionId
        tools:
          - name: BuildCodingTaskDirectionCards
            className: BuildCodingTaskDirectionCardsTool
            namespace: Generated.CodingAgent.Tools
            description: Builds implementation direction cards from repository context.
            skillRef: ./skills/coding-direction.yaml
            bindingType: CodingAgent.Tools.CodingDirectionCardBinder
        frames:
          - id: coding.intake
            className: CodingIntakeFrame
            namespace: Generated.CodingAgent.Frames
            workItemKind: coding.intake
            actor: SmallModel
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
                - $ref: ./prompts.yaml#/layers/4
            output:
              type: InteractionSpecOutput
              artifactKind: CodingDirectionInteraction
              requiresStoredInteractionSpec: true
            transition:
              mayReduce: true
              requiresUserInteraction: true
        deployment:
          entryFrameId: coding.intake
          entryGoal: Turn the user's coding request into the first implementation direction.
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(root);

        Assert.True(module.IsValid);
        var frame = Assert.Single(module.FrameComponents);
        Assert.Equal(5, frame.PromptLayers.Count);
        Assert.Contains("[PromptLayer:L5Kernel]", frame.SystemPrompt);
        Assert.Contains("[PromptLayer:L1Capabilities]", frame.SystemPrompt);
        Assert.Contains("BuildCodingTaskDirectionCards: Builds implementation direction cards from repository context.", frame.SystemPrompt);
        Assert.Contains("CodingTaskDirectionCards", frame.SystemPrompt);
        Assert.Contains("Artifact kind: CodingDirectionInteraction", frame.SystemPrompt);
        Assert.Contains("[PromptLayer:L0UserInterjection]", frame.UserPrompt);
        Assert.Contains("Current user request: {{goal}}", frame.UserPrompt);

        var generatedFrame = Assert.Single(module.GeneratedSourceFiles, file => file.RelativePath == "Frames/CodingIntakeFrame.cs");
        Assert.Contains("private const string SystemPromptTemplate", generatedFrame.Contents);
        Assert.Contains("[PromptLayer:L3Duty]", generatedFrame.Contents);
        var generatedDebugFrame = Assert.Single(module.GeneratedSourceFiles, file => file.RelativePath == "Debug/Frames/CodingIntakeFrameDebug.cs");
        Assert.Equal("debug", generatedDebugFrame.WorkflowVariant);
        Assert.DoesNotContain("[PromptLayer:L6DebugWorkflow]", generatedDebugFrame.Contents);
        var generatedDebugHook = Assert.Single(module.GeneratedSourceFiles, file => file.RelativePath == "Debug/Hooks/CodingAgentWorkflowDebugJsonDumpHook.cs");
        Assert.Equal("debug", generatedDebugHook.WorkflowVariant);
        Assert.Contains("coding.agent.workflow.debug_json_dump", generatedDebugHook.Contents);
    }

    [Fact]
    public void CompileFile_RejectsDeploymentEntryThatDoesNotMatchRegisteredFrame()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: broken-entry
        deployment:
          entryFrameId: missing_frame
        frames:
          - definitionType: {{typeof(EchoFrameDefinition).FullName}}
            allowedPrimitives:
              - FreeformText
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(EchoFrameDefinition).Assembly]
            });

        Assert.False(module.IsValid);
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "deployment_entry_frame_not_found");
    }

    [Fact]
    public void CompileFile_ReportsMissingTypesAndUnknownPrimitives()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", """
        module:
          id: broken
        allowedPrimitives:
          - VolcanoClimbPicker
        interactionSubmissionReducers:
          - type: Missing.Type.Name
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(root);

        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "unknown_interaction_primitive");
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "type_not_found");
        Assert.False(module.IsValid);
    }

    [Fact]
    public void CompileFile_RejectsHollowGeneratedFrameDefinitions()
    {
        using var temp = new TempDefinitionDirectory();
        var root = temp.Write("module.yaml", $$"""
        module:
          id: hollow-generated
        frames:
          - definitionType: {{typeof(HollowGeneratedFrameDefinition).FullName}}
            allowedPrimitives:
              - ExplanationText
        """);

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            root,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = [typeof(HollowGeneratedFrameDefinition).Assembly]
            });

        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "frame_manifest_missing");
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "frame_output_contract_missing");
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "frame_transition_policy_missing");
        Assert.False(module.IsValid);
    }

    private sealed class TempDefinitionDirectory : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"cf_yaml_{Guid.NewGuid():N}");

        public TempDefinitionDirectory()
        {
            Directory.CreateDirectory(_path);
        }

        public string Write(string fileName, string content)
        {
            var path = Path.Combine(_path, fileName);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            if (Directory.Exists(_path))
            {
                Directory.Delete(_path, recursive: true);
            }
        }
    }
}

public sealed class HollowGeneratedFrameDefinition : CapabilityFrameDefinition<EchoContext, EchoOutput>
{
    public override string Id => "hollow.generated.frame";
    public override string WorkItemKind => "hollow.generated.work";
    public override ActorKind Actor => default!;
    public override CapabilityManifest Manifest => default!;
    public override OutputContract<EchoOutput> OutputContract => default!;
    public override TransitionPolicy TransitionPolicy => default!;

    public override EchoContext BuildContext(FrameExecutionContext context)
    {
        return new EchoContext(context.WorkItem.Goal);
    }

    public override PromptSpec BuildPrompt(EchoContext context)
    {
        return default!;
    }

    public override ReducerResult Reduce(
        FrameReductionContext context,
        ValidatedArtifact<EchoOutput> artifact)
    {
        return ReducerResult.Empty;
    }
}
