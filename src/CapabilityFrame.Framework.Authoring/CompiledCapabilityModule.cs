using System.Reflection;
using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.Validation;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Builder;
using CapabilityFrame.Framework.Runtime.Interactions;

namespace CapabilityFrame.Framework.Authoring;

public sealed record DefinitionDiagnostic(
    DefinitionDiagnosticSeverity Severity,
    string Code,
    string Message,
    string? SourcePath,
    int? Line,
    int? Column);

public enum DefinitionDiagnosticSeverity
{
    Info,
    Warning,
    Error
}

public sealed record CompiledDefinitionBundle(
    string ModuleId,
    string BundleHash,
    string SourcePath);

public sealed record CompiledDeploymentDefinition(
    string? EntryFrameId,
    string? EntryWorkItemKind,
    string? EntryGoal,
    IReadOnlyList<CompiledDeploymentWorkItemDefinition> InitialWorkItems)
{
    public CompiledDeploymentDefinition(
        string? entryFrameId,
        string? entryWorkItemKind,
        string? entryGoal)
        : this(entryFrameId, entryWorkItemKind, entryGoal, [])
    {
    }

    public IReadOnlyList<WorkItem> CreateInitialWorkItems(
        string sessionId,
        int createdAtRevision = 1,
        DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new ArgumentException("Session id is required.", nameof(sessionId));
        }

        var now = createdAt ?? DateTimeOffset.UtcNow;
        if (InitialWorkItems.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(EntryWorkItemKind))
            {
                return [];
            }

            return
            [
                new WorkItem(
                    "work_entry",
                    sessionId,
                    EntryWorkItemKind,
                    WorkItemStatus.Open,
                    EntryGoal ?? $"Run {EntryWorkItemKind}.",
                    createdAtRevision,
                    [],
                    null,
                    null,
                    now,
                    null,
                    null)
            ];
        }

        return InitialWorkItems
            .Select((work, index) => new WorkItem(
                work.Id,
                sessionId,
                work.WorkItemKind,
                WorkItemStatus.Open,
                work.Goal,
                createdAtRevision,
                work.DependsOnNodeIds,
                null,
                null,
                now.AddTicks(index),
                null,
                null,
                work.Schedule))
            .ToArray();
    }
}

public sealed record CompiledDeploymentWorkItemDefinition(
    string Id,
    string WorkItemKind,
    string Goal,
    IReadOnlyList<string> DependsOnNodeIds,
    WorkItemSchedule? Schedule);

public sealed record CompiledInteractionPrimitiveDefinition(
    string Name,
    string Renderer,
    string ToolName,
    string Description,
    string ParamsSchemaJson,
    string PreviewParamsJson,
    string SurroundingStructureJson);

public sealed record CompiledToolComponentDefinition(
    string Name,
    string ClassName,
    string Namespace,
    string Description,
    string? SkillRef,
    string? BindingType);

public sealed record CompiledPromptLayerDefinition(
    string Layer,
    string Role,
    string Text,
    bool IncludeTools,
    bool IncludePrimitiveCatalog,
    bool IncludeOutputContract);

public sealed record CompiledFrameComponentDefinition(
    string Id,
    string WorkItemKind,
    string ClassName,
    string Namespace,
    ActorKind Actor,
    IReadOnlyList<string> ToolNames,
    IReadOnlyList<string> AllowedPrimitives,
    ProviderAccessPolicy ProviderAccess,
    RiskPolicy RiskPolicy,
    string SystemPrompt,
    string UserPrompt,
    IReadOnlyList<CompiledPromptLayerDefinition> PromptLayers,
    string ArtifactKind,
    bool RequiresStoredInteractionSpec,
    bool LocksSideEffectPayload,
    bool MayReduce,
    bool RequiresUserInteraction,
    bool ClosesFrameOnValidArtifact);

public sealed record CompiledGeneratedSourceFile(
    string RelativePath,
    string Contents,
    string SourceKind,
    string WorkflowVariant = "runtime");

public sealed class CompiledCapabilityModule : ICapabilityFrameModule
{
    private readonly IReadOnlyList<Type> _frameTypes;
    private readonly IReadOnlyList<Type> _flowRuleTypes;
    private readonly IReadOnlyList<Type> _traceHookTypes;
    private readonly IReadOnlyList<Type> _runtimeHookTypes;
    private readonly IReadOnlyList<Type> _readModelMaterializerTypes;
    private readonly IReadOnlyList<Type> _actorTypes;
    private readonly IReadOnlyList<Type> _outputValidatorTypes;
    private readonly IReadOnlyList<Type> _submissionReducerTypes;

    public CompiledCapabilityModule(
        CompiledDefinitionBundle bundle,
        IReadOnlyList<Type> frameTypes,
        IReadOnlyList<Type> flowRuleTypes,
        IReadOnlyList<Type> traceHookTypes,
        IReadOnlyList<Type> runtimeHookTypes,
        IReadOnlyList<Type> readModelMaterializerTypes,
        IReadOnlyList<Type> actorTypes,
        IReadOnlyList<Type> outputValidatorTypes,
        IReadOnlyList<Type> submissionReducerTypes,
        CompiledDeploymentDefinition deployment,
        IReadOnlyList<CompiledInteractionPrimitiveDefinition> interactionPrimitives,
        IReadOnlyList<CompiledToolComponentDefinition> toolComponents,
        IReadOnlyList<CompiledFrameComponentDefinition> frameComponents,
        IReadOnlyList<CompiledGeneratedSourceFile> generatedSourceFiles,
        IReadOnlyList<DefinitionDiagnostic> diagnostics)
    {
        Bundle = bundle;
        _frameTypes = frameTypes;
        _flowRuleTypes = flowRuleTypes;
        _traceHookTypes = traceHookTypes;
        _runtimeHookTypes = runtimeHookTypes;
        _readModelMaterializerTypes = readModelMaterializerTypes;
        _actorTypes = actorTypes;
        _outputValidatorTypes = outputValidatorTypes;
        _submissionReducerTypes = submissionReducerTypes;
        Deployment = deployment;
        InteractionPrimitives = interactionPrimitives;
        ToolComponents = toolComponents;
        FrameComponents = frameComponents;
        GeneratedSourceFiles = generatedSourceFiles;
        Diagnostics = diagnostics;
    }

    public CompiledDefinitionBundle Bundle { get; }
    public CompiledDeploymentDefinition Deployment { get; }
    public IReadOnlyList<CompiledInteractionPrimitiveDefinition> InteractionPrimitives { get; }
    public IReadOnlyList<CompiledToolComponentDefinition> ToolComponents { get; }
    public IReadOnlyList<CompiledFrameComponentDefinition> FrameComponents { get; }
    public IReadOnlyList<CompiledGeneratedSourceFile> GeneratedSourceFiles { get; }
    public IReadOnlyList<DefinitionDiagnostic> Diagnostics { get; }
    public bool IsValid => Diagnostics.All(diagnostic => diagnostic.Severity != DefinitionDiagnosticSeverity.Error);

    public void Configure(ICapabilityFrameBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!IsValid)
        {
            var first = Diagnostics.First(diagnostic => diagnostic.Severity == DefinitionDiagnosticSeverity.Error);
            throw new InvalidOperationException($"Compiled module '{Bundle.ModuleId}' is invalid: {first.Code}: {first.Message}");
        }

        foreach (var type in _frameTypes)
        {
            builder.AddFrame((ICapabilityFrameDefinition)Create(type));
        }

        foreach (var type in _flowRuleTypes)
        {
            builder.AddFlowRule((IFrameFlowRule)Create(type));
        }

        foreach (var type in _traceHookTypes)
        {
            builder.AddTraceHook((ITraceHook)Create(type));
        }

        foreach (var type in _runtimeHookTypes)
        {
            builder.AddRuntimeHook((IRuntimeHook)Create(type));
        }

        foreach (var type in _readModelMaterializerTypes)
        {
            builder.AddReadModelMaterializer((IReadModelMaterializer)Create(type));
        }

        foreach (var type in _actorTypes)
        {
            builder.AddActor((IFrameActor)Create(type));
        }

        foreach (var type in _outputValidatorTypes)
        {
            builder.AddOutputValidator((IOutputValidator)Create(type));
        }

        foreach (var type in _submissionReducerTypes)
        {
            builder.AddInteractionSubmissionReducer((IInteractionSubmissionReducer)Create(type));
        }
    }

    private static object Create(Type type)
    {
        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Could not create definition type '{type.FullName}'.");
    }
}

public static class CompiledCapabilityModuleBuilderExtensions
{
    public static ICapabilityFrameBuilder AddCompiledModule(
        this ICapabilityFrameBuilder builder,
        CompiledCapabilityModule module)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(module);
        module.Configure(builder);
        return builder;
    }
}

public sealed class CapabilityModuleCompilerOptions
{
    public IReadOnlyList<Assembly> Assemblies { get; init; } = AppDomain.CurrentDomain.GetAssemblies();
}
