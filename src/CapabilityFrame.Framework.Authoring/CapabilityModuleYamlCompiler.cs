using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.Validation;
using CapabilityFrame.Framework.Abstractions.WorkItems;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Interactions;
using YamlDotNet.RepresentationModel;

namespace CapabilityFrame.Framework.Authoring;

public sealed class CapabilityModuleYamlCompiler
{
    private static readonly HashSet<string> KnownInteractionPrimitives = new(StringComparer.Ordinal)
    {
        "ExplanationText",
        "SingleChoice",
        "ConstraintStrengthChoice",
        "DateRange",
        "CandidateCards",
        "OptionSetCheckpoint",
        "ConfirmBookable",
        "FreeformText"
    };

    public CompiledCapabilityModule CompileFile(
        string sourcePath,
        CapabilityModuleCompilerOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path is required.", nameof(sourcePath));
        }

        var fullPath = Path.GetFullPath(sourcePath);
        var diagnostics = new List<DefinitionDiagnostic>();
        var root = LoadAndResolve(fullPath, diagnostics);
        var moduleId = ReadScalar(root, "module", "id") ?? Path.GetFileNameWithoutExtension(fullPath);
        var assemblies = (options ?? new CapabilityModuleCompilerOptions()).Assemblies;

        var primitiveDefinitions = ReadPrimitiveDefinitions(root, diagnostics, fullPath);
        var toolComponents = ReadToolComponentDefinitions(root, moduleId, diagnostics, fullPath);
        var frameComponents = ReadFrameComponentDefinitions(root, moduleId, toolComponents, diagnostics, fullPath);
        var generatedSourceFiles = DeclarativeComponentSourceEmitter.Emit(moduleId, frameComponents, toolComponents);

        var frameTypes = BindFrameTypeList(root, assemblies, diagnostics, fullPath);
        var flowRuleTypes = BindTypeList<IFrameFlowRule>(root, "flowRules", "type", assemblies, diagnostics, fullPath);
        var traceHookTypes = BindTypeList<ITraceHook>(root, "traceHooks", "type", assemblies, diagnostics, fullPath);
        var runtimeHookTypes = BindTypeList<IRuntimeHook>(root, "runtimeHooks", "type", assemblies, diagnostics, fullPath);
        var readModelTypes = BindTypeList<IReadModelMaterializer>(root, "readModelMaterializers", "type", assemblies, diagnostics, fullPath);
        var actorTypes = BindTypeList<IFrameActor>(root, "actors", "type", assemblies, diagnostics, fullPath);
        var outputValidatorTypes = BindTypeList<IOutputValidator>(root, "outputValidators", "type", assemblies, diagnostics, fullPath);
        var submissionReducerTypes = BindTypeList<IInteractionSubmissionReducer>(root, "interactionSubmissionReducers", "type", assemblies, diagnostics, fullPath);

        ValidateFrameDefinitions(frameTypes, diagnostics, fullPath);
        var deployment = ReadDeploymentDefinition(root, frameTypes, frameComponents, diagnostics, fullPath);
        ValidatePrimitiveLists(root, primitiveDefinitions, diagnostics, fullPath);

        return new CompiledCapabilityModule(
            new CompiledDefinitionBundle(moduleId, HashFile(fullPath), fullPath),
            frameTypes,
            flowRuleTypes,
            traceHookTypes,
            runtimeHookTypes,
            readModelTypes,
            actorTypes,
            outputValidatorTypes,
            submissionReducerTypes,
            deployment,
            primitiveDefinitions,
            toolComponents,
            frameComponents,
            generatedSourceFiles,
            diagnostics);
    }

    private static YamlMappingNode LoadAndResolve(
        string sourcePath,
        List<DefinitionDiagnostic> diagnostics)
    {
        var root = LoadYaml(sourcePath, diagnostics);
        var resolved = ResolveRefs(root, Path.GetDirectoryName(sourcePath) ?? Directory.GetCurrentDirectory(), diagnostics, []);
        if (resolved is not YamlMappingNode mapping)
        {
            diagnostics.Add(Error("module_root_not_mapping", "Root YAML document must be a mapping.", sourcePath, resolved));
            return new YamlMappingNode();
        }

        return mapping;
    }

    private static YamlNode LoadYaml(string sourcePath, List<DefinitionDiagnostic> diagnostics)
    {
        try
        {
            using var reader = File.OpenText(sourcePath);
            var stream = new YamlStream();
            stream.Load(reader);
            if (stream.Documents.Count == 0)
            {
                diagnostics.Add(Error("empty_document", "YAML document is empty.", sourcePath, null));
                return new YamlMappingNode();
            }

            return stream.Documents[0].RootNode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new DefinitionDiagnostic(
                DefinitionDiagnosticSeverity.Error,
                "read_failed",
                ex.Message,
                sourcePath,
                null,
                null));
            return new YamlMappingNode();
        }
    }

    private static YamlNode ResolveRefs(
        YamlNode node,
        string baseDirectory,
        List<DefinitionDiagnostic> diagnostics,
        HashSet<string> stack)
    {
        if (node is YamlMappingNode mapping &&
            TryGetScalar(mapping, "$ref", out var reference) &&
            mapping.Children.Count == 1)
        {
            return ResolveReference(reference, baseDirectory, diagnostics, stack, node);
        }

        if (node is YamlMappingNode mappingNode)
        {
            var resolved = new YamlMappingNode();
            foreach (var pair in mappingNode.Children)
            {
                resolved.Add(pair.Key, ResolveRefs(pair.Value, baseDirectory, diagnostics, stack));
            }

            return resolved;
        }

        if (node is YamlSequenceNode sequence)
        {
            var resolved = new YamlSequenceNode();
            foreach (var child in sequence.Children)
            {
                resolved.Add(ResolveRefs(child, baseDirectory, diagnostics, stack));
            }

            return resolved;
        }

        return node;
    }

    private static YamlNode ResolveReference(
        string reference,
        string baseDirectory,
        List<DefinitionDiagnostic> diagnostics,
        HashSet<string> stack,
        YamlNode sourceNode)
    {
        var split = reference.Split('#', 2);
        var targetPath = Path.GetFullPath(Path.Combine(baseDirectory, split[0]));
        var pointer = split.Length == 2 ? split[1] : "";
        var key = $"{targetPath}#{pointer}";
        if (!stack.Add(key))
        {
            diagnostics.Add(Error("ref_cycle", $"YAML reference cycle detected at '{reference}'.", targetPath, sourceNode));
            return new YamlMappingNode();
        }

        var targetRoot = LoadYaml(targetPath, diagnostics);
        var targetNode = NavigatePointer(targetRoot, pointer, diagnostics, targetPath, sourceNode);
        var resolved = ResolveRefs(targetNode, Path.GetDirectoryName(targetPath) ?? baseDirectory, diagnostics, stack);
        stack.Remove(key);
        return resolved;
    }

    private static YamlNode NavigatePointer(
        YamlNode root,
        string pointer,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath,
        YamlNode sourceNode)
    {
        if (string.IsNullOrWhiteSpace(pointer) || pointer == "/")
        {
            return root;
        }

        if (!pointer.StartsWith("/", StringComparison.Ordinal))
        {
            diagnostics.Add(Error("invalid_ref_pointer", $"Reference pointer '{pointer}' must start with '/'.", sourcePath, sourceNode));
            return new YamlMappingNode();
        }

        var current = root;
        foreach (var rawSegment in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var segment = rawSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current is YamlMappingNode mapping)
            {
                var match = mapping.Children
                    .FirstOrDefault(pair => pair.Key is YamlScalarNode scalar && string.Equals(scalar.Value, segment, StringComparison.Ordinal));
                if (match.Key is null)
                {
                    diagnostics.Add(Error("ref_target_missing", $"Reference segment '{segment}' was not found.", sourcePath, current));
                    return new YamlMappingNode();
                }

                current = match.Value;
                continue;
            }

            if (current is YamlSequenceNode sequence && int.TryParse(segment, out var index) && index >= 0 && index < sequence.Children.Count)
            {
                current = sequence.Children[index];
                continue;
            }

            diagnostics.Add(Error("ref_target_not_addressable", $"Reference segment '{segment}' cannot be applied here.", sourcePath, current));
            return new YamlMappingNode();
        }

        return current;
    }

    private static IReadOnlyList<Type> BindTypeList<TContract>(
        YamlMappingNode root,
        string sectionName,
        string typeProperty,
        IReadOnlyList<Assembly> assemblies,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, sectionName, out var node))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("section_not_sequence", $"Section '{sectionName}' must be a sequence.", sourcePath, node));
            return [];
        }

        var bound = new List<Type>();
        foreach (var child in sequence.Children)
        {
            if (child is not YamlMappingNode item)
            {
                diagnostics.Add(Error("registration_not_mapping", $"Each item in '{sectionName}' must be a mapping.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(item, typeProperty, out var typeName))
            {
                diagnostics.Add(Error("type_missing", $"Item in '{sectionName}' must define '{typeProperty}'.", sourcePath, child));
                continue;
            }

            var type = ResolveType(typeName, assemblies);
            if (type is null)
            {
                diagnostics.Add(Error("type_not_found", $"Type '{typeName}' could not be found.", sourcePath, child));
                continue;
            }

            if (!typeof(TContract).IsAssignableFrom(type))
            {
                diagnostics.Add(Error("type_contract_mismatch", $"Type '{typeName}' does not implement '{typeof(TContract).Name}'.", sourcePath, child));
                continue;
            }

            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                diagnostics.Add(Error("type_missing_default_constructor", $"Type '{typeName}' must have a public parameterless constructor for YAML registration.", sourcePath, child));
                continue;
            }

            bound.Add(type);
        }

        return bound;
    }

    private static IReadOnlyList<Type> BindFrameTypeList(
        YamlMappingNode root,
        IReadOnlyList<Assembly> assemblies,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, "frames", out var node))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("section_not_sequence", "Section 'frames' must be a sequence.", sourcePath, node));
            return [];
        }

        var bound = new List<Type>();
        foreach (var child in sequence.Children)
        {
            if (child is not YamlMappingNode item)
            {
                diagnostics.Add(Error("registration_not_mapping", "Each item in 'frames' must be a mapping.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(item, "definitionType", out var typeName))
            {
                if (IsDeclarativeFrameComponent(item))
                {
                    continue;
                }

                diagnostics.Add(Error("type_missing", "Item in 'frames' must define 'definitionType' or declarative frame fields 'id', 'className', and 'workItemKind'.", sourcePath, child));
                continue;
            }

            var type = ResolveType(typeName, assemblies);
            if (type is null)
            {
                diagnostics.Add(Error("type_not_found", $"Type '{typeName}' could not be found.", sourcePath, child));
                continue;
            }

            if (!typeof(ICapabilityFrameDefinition).IsAssignableFrom(type))
            {
                diagnostics.Add(Error("type_contract_mismatch", $"Type '{typeName}' does not implement '{nameof(ICapabilityFrameDefinition)}'.", sourcePath, child));
                continue;
            }

            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                diagnostics.Add(Error("type_missing_default_constructor", $"Type '{typeName}' must have a public parameterless constructor for YAML registration.", sourcePath, child));
                continue;
            }

            bound.Add(type);
        }

        return bound;
    }

    private static Type? ResolveType(string typeName, IReadOnlyList<Assembly> assemblies)
    {
        var type = Type.GetType(typeName, throwOnError: false);
        if (type is not null)
        {
            return type;
        }

        return assemblies
            .Select(assembly => assembly.GetType(typeName, throwOnError: false))
            .FirstOrDefault(candidate => candidate is not null);
    }

    private static void ValidateFrameDefinitions(
        IReadOnlyList<Type> frameTypes,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        foreach (var type in frameTypes)
        {
            ICapabilityFrameDefinition definition;
            try
            {
                definition = (ICapabilityFrameDefinition)(Activator.CreateInstance(type)
                    ?? throw new InvalidOperationException("Constructor returned null."));
            }
            catch (Exception ex)
            {
                diagnostics.Add(new DefinitionDiagnostic(
                    DefinitionDiagnosticSeverity.Error,
                    "frame_definition_create_failed",
                    $"Frame definition '{type.FullName}' could not be instantiated: {ex.Message}",
                    sourcePath,
                    null,
                    null));
                continue;
            }

            ValidateFrameDefinition(type, definition, diagnostics, sourcePath);
        }
    }

    private static void ValidateFrameDefinition(
        Type type,
        ICapabilityFrameDefinition definition,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(ReadProperty(() => definition.Id)))
        {
            diagnostics.Add(FrameError("frame_id_missing", type, "Frame definition must expose a non-empty Id.", sourcePath));
        }

        if (string.IsNullOrWhiteSpace(ReadProperty(() => definition.WorkItemKind)))
        {
            diagnostics.Add(FrameError("frame_work_item_kind_missing", type, "Frame definition must expose a non-empty WorkItemKind.", sourcePath));
        }

        var manifest = ReadProperty(() => definition.Manifest);
        if (manifest is null)
        {
            diagnostics.Add(FrameError("frame_manifest_missing", type, "Frame definition Manifest must not be null.", sourcePath));
        }

        var outputContract = ReadProperty(() => definition.UntypedOutputContract);
        if (outputContract is null)
        {
            diagnostics.Add(FrameError("frame_output_contract_missing", type, "Frame definition OutputContract must not be null.", sourcePath));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(outputContract.ArtifactKind))
            {
                diagnostics.Add(FrameError("frame_output_artifact_kind_missing", type, "Frame output contract must declare a non-empty ArtifactKind.", sourcePath));
            }

            if (string.IsNullOrWhiteSpace(outputContract.ContractVersion))
            {
                diagnostics.Add(FrameError("frame_output_contract_version_missing", type, "Frame output contract must declare a non-empty ContractVersion.", sourcePath));
            }
        }

        var transitionPolicy = ReadProperty(() => definition.TransitionPolicy);
        if (transitionPolicy is null)
        {
            diagnostics.Add(FrameError("frame_transition_policy_missing", type, "Frame definition TransitionPolicy must not be null.", sourcePath));
        }
    }

    private static T? ReadProperty<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch
        {
            return default;
        }
    }

    private static DefinitionDiagnostic FrameError(
        string code,
        Type type,
        string message,
        string sourcePath)
    {
        return new DefinitionDiagnostic(
            DefinitionDiagnosticSeverity.Error,
            code,
            $"{message} Type: '{type.FullName}'.",
            sourcePath,
            null,
            null);
    }

    private static void ValidatePrimitiveLists(
        YamlMappingNode root,
        IReadOnlyList<CompiledInteractionPrimitiveDefinition> primitiveDefinitions,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        var declaredPrimitiveNames = primitiveDefinitions
            .Select(definition => definition.Name)
            .ToHashSet(StringComparer.Ordinal);

        ValidatePrimitiveSequence(root, "allowedPrimitives", declaredPrimitiveNames, diagnostics, sourcePath);

        if (!TryGet(root, "frames", out var framesNode) || framesNode is not YamlSequenceNode frames)
        {
            return;
        }

        foreach (var frame in frames.Children.OfType<YamlMappingNode>())
        {
            ValidatePrimitiveSequence(frame, "interactionPrimitives", declaredPrimitiveNames, diagnostics, sourcePath);
            ValidatePrimitiveSequence(frame, "allowedPrimitives", declaredPrimitiveNames, diagnostics, sourcePath);
        }
    }

    private static IReadOnlyList<CompiledInteractionPrimitiveDefinition> ReadPrimitiveDefinitions(
        YamlMappingNode root,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, "interactionPrimitives", out var node))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("primitive_section_not_sequence", "'interactionPrimitives' must be a sequence.", sourcePath, node));
            return [];
        }

        var definitions = new List<CompiledInteractionPrimitiveDefinition>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in sequence.Children)
        {
            if (child is YamlScalarNode scalar)
            {
                if (string.IsNullOrWhiteSpace(scalar.Value))
                {
                    diagnostics.Add(Error("primitive_not_scalar", "'interactionPrimitives' contains an empty primitive name.", sourcePath, child));
                    continue;
                }

                if (!KnownInteractionPrimitives.Contains(scalar.Value))
                {
                    diagnostics.Add(Error("unknown_interaction_primitive", $"Unknown interaction primitive '{scalar.Value}'. Custom primitives must be mappings with a name, renderer, and schema.", sourcePath, child));
                    continue;
                }

                if (names.Add(scalar.Value))
                {
                    definitions.Add(BuiltInPrimitiveDefinition(scalar.Value));
                }

                continue;
            }

            if (child is not YamlMappingNode mapping)
            {
                diagnostics.Add(Error("primitive_definition_not_mapping", "Custom interaction primitive definitions must be mappings.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(mapping, "name", out var name))
            {
                diagnostics.Add(Error("primitive_name_missing", "Custom interaction primitive definitions must declare 'name'.", sourcePath, child));
                continue;
            }

            if (!names.Add(name))
            {
                diagnostics.Add(Error("primitive_duplicate", $"Interaction primitive '{name}' is declared more than once.", sourcePath, child));
                continue;
            }

            var renderer = ReadOptionalScalar(mapping, "renderer") ?? name;
            definitions.Add(new CompiledInteractionPrimitiveDefinition(
                name,
                renderer,
                ReadOptionalScalar(mapping, "toolName") ?? $"Use{name}",
                ReadOptionalScalar(mapping, "description") ?? $"Static UI primitive rendered by '{renderer}'.",
                ReadJsonValue(mapping, ["paramsSchemaJson", "paramsSchema"], "{}", diagnostics, sourcePath),
                ReadJsonValue(mapping, ["previewParamsJson", "previewParams"], "{}", diagnostics, sourcePath),
                ReadJsonValue(mapping, ["surroundingStructureJson", "surroundingStructure"], "{}", diagnostics, sourcePath)));
        }

        return definitions;
    }

    private static IReadOnlyList<CompiledToolComponentDefinition> ReadToolComponentDefinitions(
        YamlMappingNode root,
        string moduleId,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, "tools", out var node))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("tools_section_not_sequence", "'tools' must be a sequence.", sourcePath, node));
            return [];
        }

        var tools = new List<CompiledToolComponentDefinition>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in sequence.Children)
        {
            if (child is YamlScalarNode scalar)
            {
                if (string.IsNullOrWhiteSpace(scalar.Value))
                {
                    diagnostics.Add(Error("tool_name_missing", "Tool component scalar entries must not be empty.", sourcePath, child));
                    continue;
                }

                var scalarName = scalar.Value.Trim();
                if (!names.Add(scalarName))
                {
                    diagnostics.Add(Error("tool_duplicate", $"Tool component '{scalarName}' is declared more than once.", sourcePath, child));
                    continue;
                }

                tools.Add(new CompiledToolComponentDefinition(
                    scalarName,
                    ToPascalIdentifier(scalarName, "Tool"),
                    $"{ToNamespace(moduleId)}.Tools",
                    $"Model-callable tool '{scalarName}'.",
                    null,
                    null));
                continue;
            }

            if (child is not YamlMappingNode mapping)
            {
                diagnostics.Add(Error("tool_definition_not_mapping", "Tool component definitions must be mappings.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(mapping, "name", out var name))
            {
                diagnostics.Add(Error("tool_name_missing", "Tool component definitions must declare 'name'.", sourcePath, child));
                continue;
            }

            if (!names.Add(name))
            {
                diagnostics.Add(Error("tool_duplicate", $"Tool component '{name}' is declared more than once.", sourcePath, child));
                continue;
            }

            var @namespace = ReadOptionalScalar(mapping, "namespace") ?? $"{ToNamespace(moduleId)}.Tools";
            tools.Add(new CompiledToolComponentDefinition(
                name,
                ReadOptionalScalar(mapping, "className") ?? ToPascalIdentifier(name, "Tool"),
                @namespace,
                ReadOptionalScalar(mapping, "description") ?? $"Model-callable tool '{name}'.",
                ReadOptionalScalar(mapping, "skillRef"),
                ReadOptionalScalar(mapping, "bindingType")));
        }

        return tools;
    }

    private static IReadOnlyList<CompiledFrameComponentDefinition> ReadFrameComponentDefinitions(
        YamlMappingNode root,
        string moduleId,
        IReadOnlyList<CompiledToolComponentDefinition> tools,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, "frames", out var node) || node is not YamlSequenceNode sequence)
        {
            return [];
        }

        var declaredTools = tools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        var frames = new List<CompiledFrameComponentDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in sequence.Children)
        {
            if (child is not YamlMappingNode mapping || !IsDeclarativeFrameComponent(mapping))
            {
                continue;
            }

            if (!TryGetScalar(mapping, "id", out var id))
            {
                diagnostics.Add(Error("frame_component_id_missing", "Declarative frame components must declare 'id'.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(mapping, "workItemKind", out var workItemKind))
            {
                diagnostics.Add(Error("frame_component_work_item_missing", $"Declarative frame '{id}' must declare 'workItemKind'.", sourcePath, child));
                continue;
            }

            if (!ids.Add(id))
            {
                diagnostics.Add(Error("frame_component_duplicate", $"Declarative frame component '{id}' is declared more than once.", sourcePath, child));
                continue;
            }

            var toolNames = ReadStringSequence(mapping, "tools", diagnostics, sourcePath);
            foreach (var toolName in toolNames.Where(toolName => !declaredTools.Contains(toolName)))
            {
                diagnostics.Add(Error("frame_tool_not_declared", $"Declarative frame '{id}' references undeclared tool '{toolName}'. Declare it in top-level tools[].", sourcePath, child));
            }

            var outputType = ReadScalar(mapping, "output", "type") ?? "InteractionSpecOutput";
            if (!IsInteractionSpecOutput(outputType))
            {
                diagnostics.Add(Error("frame_component_output_not_supported", $"Declarative frame '{id}' currently supports output.type InteractionSpecOutput only. Use definitionType for custom output '{outputType}'.", sourcePath, child));
                continue;
            }

            var allowedPrimitives = ReadStringSequence(mapping, "allowedPrimitives", diagnostics, sourcePath);
            var artifactKind = ReadScalar(mapping, "output", "artifactKind") ?? "InteractionSpecProposal";
            var prompt = ReadPromptDefinition(
                mapping,
                id,
                toolNames,
                tools,
                allowedPrimitives,
                artifactKind,
                diagnostics,
                sourcePath);
            var @namespace = ReadOptionalScalar(mapping, "namespace") ?? $"{ToNamespace(moduleId)}.Frames";
            frames.Add(new CompiledFrameComponentDefinition(
                id,
                workItemKind,
                ReadOptionalScalar(mapping, "className") ?? ToPascalIdentifier(id, "Frame"),
                @namespace,
                ReadEnum(mapping, "actor", ActorKind.SmallModel, diagnostics, sourcePath),
                toolNames,
                allowedPrimitives,
                ReadEnum(mapping, "providerAccess", ProviderAccessPolicy.None, diagnostics, sourcePath),
                ReadEnum(mapping, "risk", RiskPolicy.LowRiskWork, diagnostics, sourcePath),
                prompt.SystemPrompt,
                prompt.UserPrompt,
                prompt.Layers,
                artifactKind,
                ReadBool(mapping, ["output", "requiresStoredInteractionSpec"], defaultValue: true),
                ReadBool(mapping, ["output", "locksSideEffectPayload"], defaultValue: false),
                ReadBool(mapping, ["transition", "mayReduce"], defaultValue: true),
                ReadBool(mapping, ["transition", "requiresUserInteraction"], defaultValue: true),
                ReadBool(mapping, ["transition", "closesFrameOnValidArtifact"], defaultValue: false)));
        }

        return frames;
    }

    private sealed record PromptDefinition(
        string SystemPrompt,
        string UserPrompt,
        IReadOnlyList<CompiledPromptLayerDefinition> Layers);

    private static PromptDefinition ReadPromptDefinition(
        YamlMappingNode frame,
        string frameId,
        IReadOnlyList<string> toolNames,
        IReadOnlyList<CompiledToolComponentDefinition> tools,
        IReadOnlyList<string> allowedPrimitives,
        string artifactKind,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        var layers = ReadPromptLayers(
            frame,
            frameId,
            toolNames,
            tools,
            allowedPrimitives,
            artifactKind,
            diagnostics,
            sourcePath);

        if (layers.Count == 0)
        {
            return new PromptDefinition(
                ReadScalar(frame, "prompt", "system") ?? "You are operating inside a capability-frame runtime. Return only the contracted JSON output.",
                ReadScalar(frame, "prompt", "user") ?? "{{goal}}",
                []);
        }

        var systemPrompt = CollapsePromptLayers(
            layers.Where(layer => !string.Equals(layer.Role, "user", StringComparison.OrdinalIgnoreCase)));
        var userPrompt = CollapsePromptLayers(
            layers.Where(layer => string.Equals(layer.Role, "user", StringComparison.OrdinalIgnoreCase)));
        var inlineSystem = ReadScalar(frame, "prompt", "system");
        var inlineUser = ReadScalar(frame, "prompt", "user");

        if (!string.IsNullOrWhiteSpace(inlineSystem))
        {
            systemPrompt = AppendPromptBlock(systemPrompt, "InlineSystem", inlineSystem);
        }

        if (!string.IsNullOrWhiteSpace(inlineUser))
        {
            userPrompt = AppendPromptBlock(userPrompt, "InlineUser", inlineUser);
        }

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            systemPrompt = "You are operating inside a capability-frame runtime. Return only the contracted JSON output.";
        }

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            userPrompt = "{{goal}}";
        }

        return new PromptDefinition(systemPrompt, userPrompt, layers);
    }

    private static IReadOnlyList<CompiledPromptLayerDefinition> ReadPromptLayers(
        YamlMappingNode frame,
        string frameId,
        IReadOnlyList<string> toolNames,
        IReadOnlyList<CompiledToolComponentDefinition> tools,
        IReadOnlyList<string> allowedPrimitives,
        string artifactKind,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(frame, "prompt", out var promptNode))
        {
            return [];
        }

        if (promptNode is not YamlMappingNode prompt)
        {
            diagnostics.Add(Error("prompt_not_mapping", $"Declarative frame '{frameId}' prompt must be a mapping.", sourcePath, promptNode));
            return [];
        }

        if (!TryGet(prompt, "stack", out var stackNode))
        {
            return [];
        }

        if (stackNode is not YamlSequenceNode stack)
        {
            diagnostics.Add(Error("prompt_stack_not_sequence", $"Declarative frame '{frameId}' prompt.stack must be a sequence.", sourcePath, stackNode));
            return [];
        }

        var layers = new List<CompiledPromptLayerDefinition>();
        for (var index = 0; index < stack.Children.Count; index++)
        {
            var child = stack.Children[index];
            if (child is YamlScalarNode scalar)
            {
                if (string.IsNullOrWhiteSpace(scalar.Value))
                {
                    diagnostics.Add(Error("prompt_layer_text_missing", $"Declarative frame '{frameId}' prompt layer text must not be empty.", sourcePath, child));
                    continue;
                }

                layers.Add(new CompiledPromptLayerDefinition(
                    $"Layer{index + 1}",
                    "system",
                    scalar.Value.Trim(),
                    IncludeTools: false,
                    IncludePrimitiveCatalog: false,
                    IncludeOutputContract: false));
                continue;
            }

            if (child is not YamlMappingNode mapping)
            {
                diagnostics.Add(Error("prompt_layer_not_mapping", $"Declarative frame '{frameId}' prompt stack items must be mappings or scalar text.", sourcePath, child));
                continue;
            }

            var layer = ReadOptionalScalar(mapping, "layer")
                ?? ReadOptionalScalar(mapping, "name")
                ?? $"Layer{index + 1}";
            var role = ReadOptionalScalar(mapping, "role") ?? "system";
            if (!string.Equals(role, "system", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role, "user", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(Error("prompt_layer_role_invalid", $"Prompt layer '{layer}' role must be 'system' or 'user'.", sourcePath, child));
                role = "system";
            }

            var includeTools = ReadBool(mapping, ["includeTools"], defaultValue: false);
            var includePrimitiveCatalog = ReadBool(mapping, ["includePrimitiveCatalog"], defaultValue: false);
            var includeOutputContract = ReadBool(mapping, ["includeOutputContract"], defaultValue: false);
            var text = ReadOptionalScalar(mapping, "text") ?? "";
            text = AppendLayerIncludes(
                text,
                toolNames,
                tools,
                allowedPrimitives,
                artifactKind,
                includeTools,
                includePrimitiveCatalog,
                includeOutputContract);

            if (string.IsNullOrWhiteSpace(text))
            {
                diagnostics.Add(Error("prompt_layer_text_missing", $"Prompt layer '{layer}' must define 'text' or include generated capability/contract content.", sourcePath, child));
                continue;
            }

            layers.Add(new CompiledPromptLayerDefinition(
                layer,
                role.ToLowerInvariant(),
                text,
                includeTools,
                includePrimitiveCatalog,
                includeOutputContract));
        }

        return layers;
    }

    private static string AppendLayerIncludes(
        string text,
        IReadOnlyList<string> toolNames,
        IReadOnlyList<CompiledToolComponentDefinition> tools,
        IReadOnlyList<string> allowedPrimitives,
        string artifactKind,
        bool includeTools,
        bool includePrimitiveCatalog,
        bool includeOutputContract)
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(text))
        {
            builder.AppendLine(text.Trim());
        }

        if (includeTools)
        {
            AppendPromptSection(builder, "Available model tools");
            var toolByName = tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
            if (toolNames.Count == 0)
            {
                builder.AppendLine("- No model-callable tools are exposed in this frame.");
            }
            else
            {
                foreach (var toolName in toolNames)
                {
                    if (toolByName.TryGetValue(toolName, out var tool))
                    {
                        builder.Append("- ");
                        builder.Append(tool.Name);
                        builder.Append(": ");
                        builder.AppendLine(tool.Description);
                        continue;
                    }

                    builder.Append("- ");
                    builder.Append(toolName);
                    builder.AppendLine(": declared by frame but not resolved.");
                }
            }
        }

        if (includePrimitiveCatalog)
        {
            AppendPromptSection(builder, "Allowed user-interface primitives");
            if (allowedPrimitives.Count == 0)
            {
                builder.AppendLine("- No UI primitives are exposed in this frame.");
            }
            else
            {
                foreach (var primitive in allowedPrimitives)
                {
                    builder.Append("- ");
                    builder.AppendLine(primitive);
                }
            }
        }

        if (includeOutputContract)
        {
            AppendPromptSection(builder, "Output contract");
            builder.Append("- Artifact kind: ");
            builder.AppendLine(artifactKind);
            builder.AppendLine("- Return one valid InteractionSpecOutput JSON object.");
            builder.AppendLine("- Every component primitiveName must be one of the allowed user-interface primitives.");
        }

        return builder.ToString().Trim();
    }

    private static void AppendPromptSection(StringBuilder builder, string title)
    {
        if (builder.Length > 0)
        {
            builder.AppendLine();
        }

        builder.AppendLine(title + ":");
    }

    private static string CollapsePromptLayers(IEnumerable<CompiledPromptLayerDefinition> layers)
    {
        var builder = new StringBuilder();
        foreach (var layer in layers)
        {
            builder.AppendLine($"[PromptLayer:{layer.Layer}]");
            builder.AppendLine(layer.Text.Trim());
            builder.AppendLine();
        }

        return builder.ToString().Trim();
    }

    private static string AppendPromptBlock(string existing, string label, string text)
    {
        if (string.IsNullOrWhiteSpace(existing))
        {
            return $"[PromptLayer:{label}]{Environment.NewLine}{text.Trim()}";
        }

        return $"{existing.Trim()}{Environment.NewLine}{Environment.NewLine}[PromptLayer:{label}]{Environment.NewLine}{text.Trim()}";
    }

    private static CompiledDeploymentDefinition ReadDeploymentDefinition(
        YamlMappingNode root,
        IReadOnlyList<Type> frameTypes,
        IReadOnlyList<CompiledFrameComponentDefinition> frameComponents,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(root, "deployment", out var node))
        {
            return new CompiledDeploymentDefinition(null, null, null);
        }

        if (node is not YamlMappingNode deployment)
        {
            diagnostics.Add(Error("deployment_not_mapping", "'deployment' must be a mapping.", sourcePath, node));
            return new CompiledDeploymentDefinition(null, null, null);
        }

        var entryFrameId = ReadOptionalScalar(deployment, "entryFrameId");
        var entryWorkItemKind = ReadOptionalScalar(deployment, "entryWorkItemKind");
        var entryGoal = ReadOptionalScalar(deployment, "entryGoal");
        var initialWorkItems = ReadDeploymentWorkItems(deployment, diagnostics, sourcePath);
        if (string.IsNullOrWhiteSpace(entryFrameId) &&
            string.IsNullOrWhiteSpace(entryWorkItemKind) &&
            initialWorkItems.Count == 0)
        {
            diagnostics.Add(Error(
                "deployment_entry_missing",
                "'deployment' must declare 'entryFrameId', 'entryWorkItemKind', or 'workItems'.",
                sourcePath,
                node));
            return new CompiledDeploymentDefinition(null, null, entryGoal, initialWorkItems);
        }

        var frames = InstantiateFrameDefinitions(frameTypes, diagnostics, sourcePath);
        foreach (var workItem in initialWorkItems)
        {
            var registeredFrame = frames.Any(frame =>
                    string.Equals(frame.WorkItemKind, workItem.WorkItemKind, StringComparison.Ordinal)) ||
                frameComponents.Any(frame =>
                    string.Equals(frame.WorkItemKind, workItem.WorkItemKind, StringComparison.Ordinal));
            if (!registeredFrame)
            {
                diagnostics.Add(Error(
                    "deployment_work_item_kind_not_found",
                    $"Deployment work item '{workItem.Id}' kind '{workItem.WorkItemKind}' does not match a registered frame WorkItemKind.",
                    sourcePath,
                    node));
            }
        }

        var initialWorkItemIds = initialWorkItems
            .Select(workItem => workItem.Id)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var workItem in initialWorkItems)
        {
            var missing = workItem.Schedule?.DependsOnWorkItemIds
                .Where(id => !initialWorkItemIds.Contains(id))
                .ToArray() ?? [];
            foreach (var missingDependency in missing)
            {
                diagnostics.Add(Error(
                    "deployment_work_item_dependency_not_found",
                    $"Deployment work item '{workItem.Id}' depends on unknown work item '{missingDependency}'.",
                    sourcePath,
                    node));
            }
        }

        var frameById = string.IsNullOrWhiteSpace(entryFrameId)
            ? null
            : frames.FirstOrDefault(frame => string.Equals(frame.Id, entryFrameId, StringComparison.Ordinal));
        var declarativeFrameById = string.IsNullOrWhiteSpace(entryFrameId)
            ? null
            : frameComponents.FirstOrDefault(frame => string.Equals(frame.Id, entryFrameId, StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(entryFrameId) && frameById is null && declarativeFrameById is null)
        {
            diagnostics.Add(Error(
                "deployment_entry_frame_not_found",
                $"Deployment entry frame '{entryFrameId}' does not match a registered frame Id.",
                sourcePath,
                node));
        }

        var framesByWorkKind = string.IsNullOrWhiteSpace(entryWorkItemKind)
            ? Array.Empty<ICapabilityFrameDefinition>()
            : frames
                .Where(frame => string.Equals(frame.WorkItemKind, entryWorkItemKind, StringComparison.Ordinal))
                .ToArray();
        var declarativeFramesByWorkKind = string.IsNullOrWhiteSpace(entryWorkItemKind)
            ? Array.Empty<CompiledFrameComponentDefinition>()
            : frameComponents
                .Where(frame => string.Equals(frame.WorkItemKind, entryWorkItemKind, StringComparison.Ordinal))
                .ToArray();
        if (!string.IsNullOrWhiteSpace(entryWorkItemKind) &&
            framesByWorkKind.Length == 0 &&
            declarativeFramesByWorkKind.Length == 0)
        {
            diagnostics.Add(Error(
                "deployment_entry_work_item_kind_not_found",
                $"Deployment entry work-item kind '{entryWorkItemKind}' does not match a registered frame WorkItemKind.",
                sourcePath,
                node));
        }

        if (frameById is not null && !string.IsNullOrWhiteSpace(entryWorkItemKind) &&
            !string.Equals(frameById.WorkItemKind, entryWorkItemKind, StringComparison.Ordinal))
        {
            diagnostics.Add(Error(
                "deployment_entry_mismatch",
                $"Deployment entry frame '{entryFrameId}' uses WorkItemKind '{frameById.WorkItemKind}', not '{entryWorkItemKind}'.",
                sourcePath,
                node));
        }

        if (declarativeFrameById is not null && !string.IsNullOrWhiteSpace(entryWorkItemKind) &&
            !string.Equals(declarativeFrameById.WorkItemKind, entryWorkItemKind, StringComparison.Ordinal))
        {
            diagnostics.Add(Error(
                "deployment_entry_mismatch",
                $"Deployment entry frame '{entryFrameId}' uses WorkItemKind '{declarativeFrameById.WorkItemKind}', not '{entryWorkItemKind}'.",
                sourcePath,
                node));
        }

        if (string.IsNullOrWhiteSpace(entryWorkItemKind) && frameById is not null)
        {
            entryWorkItemKind = frameById.WorkItemKind;
        }

        if (string.IsNullOrWhiteSpace(entryWorkItemKind) && declarativeFrameById is not null)
        {
            entryWorkItemKind = declarativeFrameById.WorkItemKind;
        }

        if (string.IsNullOrWhiteSpace(entryFrameId) && framesByWorkKind.Length == 1)
        {
            entryFrameId = framesByWorkKind[0].Id;
        }

        if (string.IsNullOrWhiteSpace(entryFrameId) && declarativeFramesByWorkKind.Length == 1)
        {
            entryFrameId = declarativeFramesByWorkKind[0].Id;
        }

        return new CompiledDeploymentDefinition(
            string.IsNullOrWhiteSpace(entryFrameId) ? null : entryFrameId,
            string.IsNullOrWhiteSpace(entryWorkItemKind) ? null : entryWorkItemKind,
            string.IsNullOrWhiteSpace(entryGoal) ? null : entryGoal,
            initialWorkItems);
    }

    private static IReadOnlyList<CompiledDeploymentWorkItemDefinition> ReadDeploymentWorkItems(
        YamlMappingNode deployment,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(deployment, "workItems", out var node))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("deployment_work_items_not_sequence", "'deployment.workItems' must be a sequence.", sourcePath, node));
            return [];
        }

        var workItems = new List<CompiledDeploymentWorkItemDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in sequence.Children)
        {
            if (child is not YamlMappingNode mapping)
            {
                diagnostics.Add(Error("deployment_work_item_not_mapping", "Deployment work items must be mappings.", sourcePath, child));
                continue;
            }

            if (!TryGetScalar(mapping, "id", out var id))
            {
                diagnostics.Add(Error("deployment_work_item_id_missing", "Deployment work items must declare 'id'.", sourcePath, child));
                continue;
            }

            if (!ids.Add(id))
            {
                diagnostics.Add(Error("deployment_work_item_duplicate", $"Deployment work item '{id}' is declared more than once.", sourcePath, child));
                continue;
            }

            var workItemKind = ReadOptionalScalar(mapping, "workItemKind") ?? ReadOptionalScalar(mapping, "kind");
            if (string.IsNullOrWhiteSpace(workItemKind))
            {
                diagnostics.Add(Error("deployment_work_item_kind_missing", $"Deployment work item '{id}' must declare 'workItemKind' or 'kind'.", sourcePath, child));
                continue;
            }

            var goal = ReadOptionalScalar(mapping, "goal");
            if (string.IsNullOrWhiteSpace(goal))
            {
                diagnostics.Add(Error("deployment_work_item_goal_missing", $"Deployment work item '{id}' must declare 'goal'.", sourcePath, child));
                continue;
            }

            workItems.Add(new CompiledDeploymentWorkItemDefinition(
                id,
                workItemKind,
                goal,
                ReadStringSequence(mapping, "dependsOnNodeIds", diagnostics, sourcePath),
                ReadWorkItemSchedule(mapping, diagnostics, sourcePath)));
        }

        return workItems;
    }

    private static WorkItemSchedule? ReadWorkItemSchedule(
        YamlMappingNode workItem,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(workItem, "schedule", out var node))
        {
            return null;
        }

        if (node is not YamlMappingNode schedule)
        {
            diagnostics.Add(Error("deployment_work_item_schedule_not_mapping", "'schedule' must be a mapping.", sourcePath, node));
            return null;
        }

        return new WorkItemSchedule(
            ReadOptionalScalar(schedule, "groupId"),
            ReadOptionalScalar(schedule, "laneId"),
            ReadStringSequence(schedule, "dependsOnWorkItemIds", diagnostics, sourcePath),
            ReadEnum(schedule, "executionKind", WorkItemExecutionKind.Foreground, diagnostics, sourcePath),
            ReadEnum(schedule, "joinPolicy", WorkItemJoinPolicy.All, diagnostics, sourcePath),
            ReadPositiveInt(schedule, "dependencyQuorum", diagnostics, sourcePath),
            ReadOptionalScalar(schedule, "epochId"),
            ReadOptionalScalar(schedule, "parentWorkItemId"),
            ReadEnum(schedule, "reductionMode", WorkItemReductionMode.Immediate, diagnostics, sourcePath));
    }

    private static IReadOnlyList<ICapabilityFrameDefinition> InstantiateFrameDefinitions(
        IReadOnlyList<Type> frameTypes,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        var definitions = new List<ICapabilityFrameDefinition>();
        foreach (var type in frameTypes)
        {
            try
            {
                definitions.Add((ICapabilityFrameDefinition)(Activator.CreateInstance(type)
                    ?? throw new InvalidOperationException("Constructor returned null.")));
            }
            catch (Exception ex)
            {
                diagnostics.Add(new DefinitionDiagnostic(
                    DefinitionDiagnosticSeverity.Error,
                    "frame_definition_create_failed",
                    $"Frame definition '{type.FullName}' could not be instantiated: {ex.Message}",
                    sourcePath,
                    null,
                    null));
            }
        }

        return definitions;
    }

    private static CompiledInteractionPrimitiveDefinition BuiltInPrimitiveDefinition(string name)
    {
        return new CompiledInteractionPrimitiveDefinition(
            name,
            name,
            $"Use{name}",
            $"Built-in interaction primitive '{name}'.",
            "{}",
            "{}",
            "{}");
    }

    private static void ValidatePrimitiveSequence(
        YamlMappingNode mapping,
        string sequenceName,
        IReadOnlySet<string> declaredPrimitiveNames,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(mapping, sequenceName, out var node))
        {
            return;
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("primitive_section_not_sequence", $"'{sequenceName}' must be a sequence.", sourcePath, node));
            return;
        }

        foreach (var child in sequence.Children)
        {
            if (child is not YamlScalarNode scalar || string.IsNullOrWhiteSpace(scalar.Value))
            {
                diagnostics.Add(Error("primitive_not_scalar", $"'{sequenceName}' contains a non-scalar primitive name.", sourcePath, child));
                continue;
            }

            if (!KnownInteractionPrimitives.Contains(scalar.Value) && !declaredPrimitiveNames.Contains(scalar.Value))
            {
                diagnostics.Add(Error("unknown_interaction_primitive", $"Unknown interaction primitive '{scalar.Value}'.", sourcePath, child));
            }
        }
    }

    private static string? ReadScalar(YamlMappingNode root, params string[] path)
    {
        YamlNode current = root;
        foreach (var segment in path)
        {
            if (current is not YamlMappingNode mapping || !TryGet(mapping, segment, out current))
            {
                return null;
            }
        }

        return current is YamlScalarNode scalar ? scalar.Value : null;
    }

    private static bool TryGet(YamlMappingNode mapping, string key, out YamlNode node)
    {
        foreach (var pair in mapping.Children)
        {
            if (pair.Key is YamlScalarNode scalar && string.Equals(scalar.Value, key, StringComparison.Ordinal))
            {
                node = pair.Value;
                return true;
            }
        }

        node = new YamlScalarNode();
        return false;
    }

    private static bool IsDeclarativeFrameComponent(YamlMappingNode mapping)
    {
        return !TryGet(mapping, "definitionType", out _)
            && (TryGet(mapping, "id", out _)
                || TryGet(mapping, "className", out _)
                || TryGet(mapping, "prompt", out _)
                || TryGet(mapping, "output", out _)
                || TryGet(mapping, "tools", out _));
    }

    private static bool TryGetScalar(YamlMappingNode mapping, string key, out string value)
    {
        if (TryGet(mapping, key, out var node) && node is YamlScalarNode scalar && !string.IsNullOrWhiteSpace(scalar.Value))
        {
            value = scalar.Value;
            return true;
        }

        value = "";
        return false;
    }

    private static IReadOnlyList<string> ReadStringSequence(
        YamlMappingNode mapping,
        string key,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        if (!TryGet(mapping, key, out var node))
        {
            return [];
        }

        if (node is YamlScalarNode scalar)
        {
            return string.IsNullOrWhiteSpace(scalar.Value) ? [] : [scalar.Value.Trim()];
        }

        if (node is not YamlSequenceNode sequence)
        {
            diagnostics.Add(Error("string_sequence_expected", $"'{key}' must be a string or string sequence.", sourcePath, node));
            return [];
        }

        var values = new List<string>();
        foreach (var child in sequence.Children)
        {
            if (child is not YamlScalarNode item || string.IsNullOrWhiteSpace(item.Value))
            {
                diagnostics.Add(Error("string_sequence_item_invalid", $"'{key}' contains a non-string or empty item.", sourcePath, child));
                continue;
            }

            values.Add(item.Value.Trim());
        }

        return values;
    }

    private static TEnum ReadEnum<TEnum>(
        YamlMappingNode mapping,
        string key,
        TEnum defaultValue,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
        where TEnum : struct
    {
        var raw = ReadOptionalScalar(mapping, key);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        if (Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        diagnostics.Add(Error("enum_value_invalid", $"'{key}' value '{raw}' is not a valid {typeof(TEnum).Name}.", sourcePath, mapping));
        return defaultValue;
    }

    private static bool ReadBool(
        YamlMappingNode mapping,
        IReadOnlyList<string> path,
        bool defaultValue)
    {
        YamlNode current = mapping;
        foreach (var segment in path)
        {
            if (current is not YamlMappingNode currentMapping || !TryGet(currentMapping, segment, out current))
            {
                return defaultValue;
            }
        }

        return current is YamlScalarNode scalar &&
            bool.TryParse(scalar.Value, out var parsed)
                ? parsed
                : defaultValue;
    }

    private static int? ReadPositiveInt(
        YamlMappingNode mapping,
        string key,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        var raw = ReadOptionalScalar(mapping, key);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (int.TryParse(raw, out var parsed) && parsed > 0)
        {
            return parsed;
        }

        diagnostics.Add(Error("int_value_invalid", $"'{key}' value '{raw}' must be a positive integer.", sourcePath, mapping));
        return null;
    }

    private static bool IsInteractionSpecOutput(string outputType)
    {
        return string.Equals(outputType, "InteractionSpecOutput", StringComparison.Ordinal)
            || string.Equals(outputType, "CapabilityFrame.Framework.Abstractions.Interactions.InteractionSpecOutput", StringComparison.Ordinal);
    }

    private static string ToNamespace(string value)
    {
        var parts = SplitIdentifierParts(value);
        return parts.Count == 0
            ? "Generated.Workflow"
            : string.Join(".", parts.Select(part => ToPascalIdentifier(part, "Part")));
    }

    private static string ToPascalIdentifier(string value, string suffix)
    {
        var parts = SplitIdentifierParts(value);
        var identifier = parts.Count == 0
            ? suffix
            : string.Concat(parts.Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        if (!identifier.EndsWith(suffix, StringComparison.Ordinal))
        {
            identifier += suffix;
        }

        if (char.IsDigit(identifier[0]))
        {
            identifier = $"Generated{identifier}";
        }

        return identifier;
    }

    private static List<string> SplitIdentifierParts(string value)
    {
        var parts = new List<string>();
        var builder = new StringBuilder();
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            if (builder.Length > 0)
            {
                parts.Add(builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            parts.Add(builder.ToString());
        }

        return parts;
    }

    private static string? ReadOptionalScalar(YamlMappingNode mapping, string key)
    {
        return TryGetScalar(mapping, key, out var value)
            ? value
            : null;
    }

    private static string ReadJsonValue(
        YamlMappingNode mapping,
        IReadOnlyList<string> keys,
        string defaultValue,
        List<DefinitionDiagnostic> diagnostics,
        string sourcePath)
    {
        foreach (var key in keys)
        {
            if (!TryGet(mapping, key, out var node))
            {
                continue;
            }

            if (node is YamlScalarNode scalar)
            {
                if (string.IsNullOrWhiteSpace(scalar.Value))
                {
                    return defaultValue;
                }

                if (IsJsonObject(scalar.Value))
                {
                    return scalar.Value;
                }

                diagnostics.Add(Error("primitive_json_invalid", $"'{key}' must contain a JSON object.", sourcePath, node));
                return defaultValue;
            }

            if (node is YamlMappingNode or YamlSequenceNode)
            {
                var json = JsonSerializer.Serialize(ConvertYamlNode(node), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                if (IsJsonObject(json))
                {
                    return json;
                }

                diagnostics.Add(Error("primitive_json_invalid", $"'{key}' must serialize to a JSON object.", sourcePath, node));
                return defaultValue;
            }

            diagnostics.Add(Error("primitive_json_invalid", $"'{key}' must contain a JSON object.", sourcePath, node));
            return defaultValue;
        }

        return defaultValue;
    }

    private static object? ConvertYamlNode(YamlNode node)
    {
        return node switch
        {
            YamlMappingNode mapping => mapping.Children.ToDictionary(
                pair => pair.Key is YamlScalarNode key ? key.Value ?? "" : pair.Key.ToString() ?? "",
                pair => ConvertYamlNode(pair.Value),
                StringComparer.Ordinal),
            YamlSequenceNode sequence => sequence.Children.Select(ConvertYamlNode).ToArray(),
            YamlScalarNode scalar => ConvertScalarValue(scalar.Value),
            _ => null
        };
    }

    private static object? ConvertScalarValue(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (bool.TryParse(value, out var boolean))
        {
            return boolean;
        }

        if (long.TryParse(value, out var integer))
        {
            return integer;
        }

        if (double.TryParse(value, out var number))
        {
            return number;
        }

        return value;
    }

    private static bool IsJsonObject(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static DefinitionDiagnostic Error(
        string code,
        string message,
        string? sourcePath,
        YamlNode? node)
    {
        return new DefinitionDiagnostic(
            DefinitionDiagnosticSeverity.Error,
            code,
            message,
            sourcePath,
            node is null ? null : checked((int)node.Start.Line),
            node is null ? null : checked((int)node.Start.Column));
    }

    private static string HashFile(string sourcePath)
    {
        using var stream = File.OpenRead(sourcePath);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
