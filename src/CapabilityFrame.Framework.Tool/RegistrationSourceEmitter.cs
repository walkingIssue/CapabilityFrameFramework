using System.Text;
using CapabilityFrame.Framework.Authoring;

namespace CapabilityFrame.Framework.Tool;

internal static class RegistrationSourceEmitter
{
    public static OutputFile? Emit(
        CompiledCapabilityModule module,
        CompileCommandOptions options)
    {
        var hasRuntime = options.Variant is WorkflowVariantSelection.All or WorkflowVariantSelection.Runtime;
        var hasDebug = options.Variant is WorkflowVariantSelection.All or WorkflowVariantSelection.Debug;
        if (!hasRuntime && !hasDebug)
        {
            return null;
        }

        var workflowName = ToPascalIdentifier(module.Bundle.ModuleId, "Workflow");
        var registrationNamespace = string.IsNullOrWhiteSpace(options.RegistrationNamespace)
            ? $"{ToNamespace(module.Bundle.ModuleId)}.Registration"
            : options.RegistrationNamespace;
        var registrationClass = string.IsNullOrWhiteSpace(options.RegistrationClassName)
            ? $"{workflowName}Registration"
            : options.RegistrationClassName;

        var builder = new StringBuilder();
        builder.AppendLine("using CapabilityFrame.Framework.Runtime.Builder;");
        builder.AppendLine();
        builder.AppendLine($"namespace {registrationNamespace};");
        builder.AppendLine();
        builder.AppendLine($"public static class {registrationClass}");
        builder.AppendLine("{");
        if (hasRuntime)
        {
            AppendRuntimeMethod(builder, module, workflowName);
        }

        if (hasRuntime && hasDebug)
        {
            builder.AppendLine();
        }

        if (hasDebug)
        {
            AppendDebugMethod(builder, module, workflowName);
        }

        builder.AppendLine("}");

        return new OutputFile(
            $"Registration/{registrationClass}.cs",
            builder.ToString(),
            "registration-extension",
            options.Variant.ToString().ToLowerInvariant());
    }

    private static void AppendRuntimeMethod(
        StringBuilder builder,
        CompiledCapabilityModule module,
        string workflowName)
    {
        builder.AppendLine($"    public static ICapabilityFrameBuilder Add{workflowName}(this ICapabilityFrameBuilder builder)");
        builder.AppendLine("    {");
        builder.AppendLine("        ArgumentNullException.ThrowIfNull(builder);");
        AppendFrameRegistrations(
            builder,
            module.FrameComponents.Select(frame => $"global::{frame.Namespace}.{frame.ClassName}").ToArray(),
            includeDebugHook: false,
            module.Bundle.ModuleId);
        builder.AppendLine("    }");
    }

    private static void AppendDebugMethod(
        StringBuilder builder,
        CompiledCapabilityModule module,
        string workflowName)
    {
        builder.AppendLine($"    public static ICapabilityFrameBuilder Add{workflowName}Debug(this ICapabilityFrameBuilder builder)");
        builder.AppendLine("    {");
        builder.AppendLine("        ArgumentNullException.ThrowIfNull(builder);");
        AppendFrameRegistrations(
            builder,
            module.FrameComponents.Select(frame => $"global::{frame.Namespace}.Debug.{frame.ClassName}Debug").ToArray(),
            includeDebugHook: true,
            module.Bundle.ModuleId);
        builder.AppendLine("    }");
    }

    private static void AppendFrameRegistrations(
        StringBuilder builder,
        IReadOnlyList<string> frameTypeNames,
        bool includeDebugHook,
        string moduleId)
    {
        if (frameTypeNames.Count == 0 && !includeDebugHook)
        {
            builder.AppendLine("        return builder;");
            return;
        }

        builder.AppendLine("        return builder");
        foreach (var frameTypeName in frameTypeNames)
        {
            builder.AppendLine($"            .AddFrame(new {frameTypeName}())");
        }

        if (includeDebugHook)
        {
            var hookTypeName = $"global::{ToNamespace(moduleId)}.Debug.Hooks.{ToPascalIdentifier(moduleId, "Workflow")}DebugJsonDumpHook";
            builder.AppendLine($"            .AddRuntimeHook(new {hookTypeName}())");
        }

        builder.AppendLine("            ;");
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
}
