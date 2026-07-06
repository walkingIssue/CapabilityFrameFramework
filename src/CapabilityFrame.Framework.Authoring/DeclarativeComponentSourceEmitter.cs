using System.Text;
using System.Text.Json;

namespace CapabilityFrame.Framework.Authoring;

public static class DeclarativeComponentSourceEmitter
{
    private sealed record SourceVariant(
        string Name,
        string PathPrefix,
        string ClassSuffix,
        string NamespaceSuffix);

    private static readonly SourceVariant RuntimeVariant = new(
        "runtime",
        "",
        "",
        "");

    private static readonly SourceVariant DebugVariant = new(
        "debug",
        "Debug/",
        "Debug",
        ".Debug");

    public static IReadOnlyList<CompiledGeneratedSourceFile> Emit(
        string moduleId,
        IReadOnlyList<CompiledFrameComponentDefinition> frameComponents,
        IReadOnlyList<CompiledToolComponentDefinition> toolComponents)
    {
        var files = new List<CompiledGeneratedSourceFile>();
        EmitVariant(files, moduleId, frameComponents, toolComponents, RuntimeVariant);
        EmitVariant(files, moduleId, frameComponents, toolComponents, DebugVariant);

        return files;
    }

    private static void EmitVariant(
        List<CompiledGeneratedSourceFile> files,
        string moduleId,
        IReadOnlyList<CompiledFrameComponentDefinition> frameComponents,
        IReadOnlyList<CompiledToolComponentDefinition> toolComponents,
        SourceVariant variant)
    {
        foreach (var tool in toolComponents)
        {
            files.Add(new CompiledGeneratedSourceFile(
                $"{variant.PathPrefix}Tools/{ToolClassName(tool, variant)}.cs",
                EmitTool(tool, variant),
                "tool-component",
                variant.Name));
        }

        foreach (var frame in frameComponents)
        {
            files.Add(new CompiledGeneratedSourceFile(
                $"{variant.PathPrefix}Frames/{FrameClassName(frame, variant)}.cs",
                EmitFrame(moduleId, frame, toolComponents, variant),
                "frame-component",
                variant.Name));
        }

        if (string.Equals(variant.Name, "debug", StringComparison.Ordinal))
        {
            var hookClassName = $"{ToPascalIdentifier(moduleId, "Workflow")}DebugJsonDumpHook";
            files.Add(new CompiledGeneratedSourceFile(
                $"{variant.PathPrefix}Hooks/{hookClassName}.cs",
                EmitDebugHook(moduleId, hookClassName),
                "debug-hook-component",
                variant.Name));
        }
    }

    private static string EmitTool(
        CompiledToolComponentDefinition tool,
        SourceVariant variant)
    {
        return $$"""
            namespace {{ToolNamespace(tool, variant)}};

            public static class {{ToolClassName(tool, variant)}}
            {
                public const string Name = {{Literal(tool.Name)}};
                public const string Description = {{Literal(tool.Description)}};
                public const string SkillRef = {{Literal(tool.SkillRef ?? "")}};
                public const string BindingType = {{Literal(tool.BindingType ?? "")}};
            }
            """;
    }

    private static string EmitFrame(
        string moduleId,
        CompiledFrameComponentDefinition frame,
        IReadOnlyList<CompiledToolComponentDefinition> toolComponents,
        SourceVariant variant)
    {
        var frameClassName = FrameClassName(frame, variant);
        var contextName = $"{frameClassName}Context";
        var usedToolComponents = frame.ToolNames
            .Select(name => toolComponents.FirstOrDefault(tool => string.Equals(tool.Name, name, StringComparison.Ordinal)))
            .Where(tool => tool is not null)
            .Cast<CompiledToolComponentDefinition>()
            .ToArray();
        var toolUsings = usedToolComponents
            .Select(tool => $"using {ToolNamespace(tool, variant)};")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var toolCapabilities = usedToolComponents.Length == 0
            ? "[]"
            : $$"""
                [
                            {{string.Join($",{Environment.NewLine}            ", usedToolComponents.Select(tool => $"new ModelToolCapability({ToolClassName(tool, variant)}.Name)"))}}
                        ]
                """;
        var allowedPrimitives = frame.AllowedPrimitives.Count == 0
            ? "[]"
            : $$"""
                [
                        {{string.Join($",{Environment.NewLine}        ", frame.AllowedPrimitives.Select(Literal))}}
                    ]
                """;
        var reduceBody = frame.RequiresStoredInteractionSpec
            ? """
                      batch.AddInteractionSpec(
                          artifact.Output.Intent,
                          artifact.Output.Components
                              .Select(component => new InteractionComponent(
                                  component.Id,
                                  component.PrimitiveName,
                                  component.ParamsJson,
                                  component.Presentation))
                              .ToArray());
                """
            : "";
        var frameId = string.Equals(variant.Name, "debug", StringComparison.Ordinal)
            ? $"{frame.Id}.debug"
            : frame.Id;

        return $$"""
            using System.Linq;
            using CapabilityFrame.Framework.Abstractions.Artifacts;
            using CapabilityFrame.Framework.Abstractions.Frames;
            using CapabilityFrame.Framework.Abstractions.Interactions;
            using CapabilityFrame.Framework.Abstractions.Reducers;
            using CapabilityFrame.Framework.Core.Reducers;
            {{string.Join(Environment.NewLine, toolUsings)}}

            namespace {{FrameNamespace(frame, variant)}};

            public sealed record {{contextName}}(string Goal, string InitialUserQuery, string ModuleId);

            public sealed class {{frameClassName}} : CapabilityFrameDefinition<{{contextName}}, InteractionSpecOutput>
            {
                private static readonly string[] AllowedPrimitives = {{allowedPrimitives}};
                private const string SystemPromptTemplate = {{Literal(frame.SystemPrompt)}};
                private const string UserPromptTemplate = {{Literal(frame.UserPrompt)}};

                public override string Id => {{Literal(frameId)}};
                public override string WorkItemKind => {{Literal(frame.WorkItemKind)}};
                public override ActorKind Actor => ActorKind.{{frame.Actor}};

                public override CapabilityManifest Manifest { get; } = new(
                    {{toolCapabilities}},
                    AllowedPrimitives.Select(name => new InteractionPrimitiveCapability(name)).ToArray(),
                    ProviderAccessPolicy.{{frame.ProviderAccess}},
                    RiskPolicy.{{frame.RiskPolicy}});

                public override OutputContract<InteractionSpecOutput> OutputContract { get; } = new(
                    ArtifactKind: {{Literal(frame.ArtifactKind)}},
                    AllowedPrimitiveNames: AllowedPrimitives,
                    RequiresStoredInteractionSpec: {{Bool(frame.RequiresStoredInteractionSpec)}},
                    LocksSideEffectPayload: {{Bool(frame.LocksSideEffectPayload)}});

                public override TransitionPolicy TransitionPolicy { get; } = new(
                    MayReduce: {{Bool(frame.MayReduce)}},
                    RequiresUserInteraction: {{Bool(frame.RequiresUserInteraction)}},
                    ClosesFrameOnValidArtifact: {{Bool(frame.ClosesFrameOnValidArtifact)}});

                public override {{contextName}} BuildContext(FrameExecutionContext context)
                {
                    return new {{contextName}}(
                        context.WorkItem.Goal,
                        context.Session.InitialUserQuery ?? string.Empty,
                        {{Literal(moduleId)}});
                }

                public override PromptSpec BuildPrompt({{contextName}} context)
                {
                    return new PromptSpec(
                        ApplyTemplate(SystemPromptTemplate, context),
                        ApplyTemplate(UserPromptTemplate, context));
                }

                public override ReducerResult Reduce(
                    FrameReductionContext context,
                    ValidatedArtifact<InteractionSpecOutput> artifact)
                {
                    var batch = new ReducerBatchBuilder(context.Session.Id, context.Session.Revision);
            {{reduceBody}}
                    batch.AddEvent(
                        {{Literal($"{frame.Id}.artifact_reduced")}},
                        artifact.Envelope.NormalizedJson ?? artifact.Envelope.RawJson,
                        sourceFrameId: context.Frame.Id,
                        sourceArtifactId: artifact.Envelope.Id);
                    return batch.Build();
                }

                private static string ApplyTemplate(string template, {{contextName}} context)
                {
                    return template
                        .Replace({{Literal("{{goal}}")}}, context.Goal, System.StringComparison.Ordinal)
                        .Replace({{Literal("{{initialUserQuery}}")}}, context.InitialUserQuery, System.StringComparison.Ordinal)
                        .Replace({{Literal("{{moduleId}}")}}, context.ModuleId, System.StringComparison.Ordinal);
                }
            }
            """;
    }

    private static string ToolClassName(
        CompiledToolComponentDefinition tool,
        SourceVariant variant)
    {
        return $"{tool.ClassName}{variant.ClassSuffix}";
    }

    private static string ToolNamespace(
        CompiledToolComponentDefinition tool,
        SourceVariant variant)
    {
        return $"{tool.Namespace}{variant.NamespaceSuffix}";
    }

    private static string FrameClassName(
        CompiledFrameComponentDefinition frame,
        SourceVariant variant)
    {
        return $"{frame.ClassName}{variant.ClassSuffix}";
    }

    private static string FrameNamespace(
        CompiledFrameComponentDefinition frame,
        SourceVariant variant)
    {
        return $"{frame.Namespace}{variant.NamespaceSuffix}";
    }

    private static string EmitDebugHook(
        string moduleId,
        string hookClassName)
    {
        return $$"""
            using CapabilityFrame.Framework.Core.Debugging;

            namespace {{ToNamespace(moduleId)}}.Debug.Hooks;

            public sealed class {{hookClassName}} : DebugJsonDumpRuntimeHook
            {
                public {{hookClassName}}()
                    : base({{Literal($"{moduleId}.debug_json_dump")}})
                {
                }
            }
            """;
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

    private static string Literal(string value)
    {
        return JsonSerializer.Serialize(value);
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
