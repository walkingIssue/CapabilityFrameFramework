using System.Reflection;
using System.Text;
using System.Text.Json;
using CapabilityFrame.Framework.Authoring;

namespace CapabilityFrame.Framework.Tool;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            Console.Error.WriteLine($"capability-frame: {ex.Message}");
            return 1;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"capability-frame: {ex.Message}");
            return 2;
        }
    }

    private static int Run(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || IsHelp(args[0]))
        {
            PrintHelp();
            return 0;
        }

        if (!string.Equals(args[0], "compile", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Unknown command '{args[0]}'.");
            PrintHelp();
            return 2;
        }

        if (args.Count > 1 && args.Skip(1).Any(IsHelp))
        {
            PrintCompileHelp();
            return 0;
        }

        var optionsResult = CompileCommandOptions.Parse(args.Skip(1).ToArray());
        if (optionsResult.Error is not null)
        {
            Console.Error.WriteLine(optionsResult.Error);
            PrintCompileHelp();
            return 2;
        }

        var options = optionsResult.Options
            ?? throw new InvalidOperationException("Compile options were unexpectedly missing.");
        var assemblyList = AppDomain.CurrentDomain.GetAssemblies().ToList();
        foreach (var assemblyPath in options.AssemblyPaths)
        {
            assemblyList.Add(Assembly.LoadFrom(Path.GetFullPath(assemblyPath)));
        }

        var module = new CapabilityModuleYamlCompiler().CompileFile(
            options.InputPath,
            new CapabilityModuleCompilerOptions
            {
                Assemblies = assemblyList
            });

        PrintDiagnostics(module.Diagnostics);

        var hasErrors = module.Diagnostics.Any(diagnostic => diagnostic.Severity == DefinitionDiagnosticSeverity.Error);
        var hasWarnings = module.Diagnostics.Any(diagnostic => diagnostic.Severity == DefinitionDiagnosticSeverity.Warning);
        if (hasErrors || (options.FailOnWarning && hasWarnings))
        {
            Console.Error.WriteLine(hasErrors
                ? "Compilation failed. No files were written."
                : "Compilation produced warnings and --fail-on-warning was set. No files were written.");
            return 1;
        }

        var outputRoot = Path.GetFullPath(options.OutputPath);
        var files = BuildOutputFiles(module, options).ToArray();
        var manifestPath = Path.GetFullPath(options.ManifestPath ?? Path.Combine(outputRoot, "capability-frame.generated.json"));
        var manifest = BuildManifest(module, options, files);

        if (options.DryRun)
        {
            PrintSummary(module, files, manifestPath, dryRun: true);
            return 0;
        }

        Directory.CreateDirectory(outputRoot);
        if (options.Clean)
        {
            CleanPreviousGeneratedFiles(outputRoot, manifestPath);
        }

        foreach (var file in files)
        {
            var path = ResolveUnder(outputRoot, file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? outputRoot);
            File.WriteAllText(path, file.Contents, Encoding.UTF8);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath) ?? outputRoot);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions), Encoding.UTF8);

        PrintSummary(module, files, manifestPath, dryRun: false);
        return 0;
    }

    private static IEnumerable<OutputFile> BuildOutputFiles(
        CompiledCapabilityModule module,
        CompileCommandOptions options)
    {
        foreach (var file in module.GeneratedSourceFiles.Where(file => ShouldEmitVariant(file.WorkflowVariant, options.Variant)))
        {
            yield return new OutputFile(file.RelativePath, file.Contents, file.SourceKind, file.WorkflowVariant);
        }

        if (!options.EmitRegistration)
        {
            yield break;
        }

        var registration = RegistrationSourceEmitter.Emit(module, options);
        if (registration is not null)
        {
            yield return registration;
        }
    }

    private static GeneratedManifest BuildManifest(
        CompiledCapabilityModule module,
        CompileCommandOptions options,
        IReadOnlyList<OutputFile> files)
    {
        return new GeneratedManifest(
            "capability-frame.generated.v1",
            module.Bundle.ModuleId,
            module.Bundle.BundleHash,
            module.Bundle.SourcePath,
            DateTimeOffset.UtcNow,
            options.Variant.ToString().ToLowerInvariant(),
            options.EmitRegistration,
            files
                .Select(file => new GeneratedManifestFile(file.RelativePath, file.SourceKind, file.WorkflowVariant))
                .ToArray(),
            module.FrameComponents
                .Select(frame => new GeneratedManifestFrame(
                    frame.Id,
                    frame.WorkItemKind,
                    frame.Namespace,
                    frame.ClassName,
                    frame.ArtifactKind))
                .ToArray(),
            module.ToolComponents
                .Select(tool => new GeneratedManifestTool(
                    tool.Name,
                    tool.Namespace,
                    tool.ClassName,
                    tool.SkillRef,
                    tool.BindingType))
                .ToArray(),
            module.InteractionPrimitives
                .Select(primitive => new GeneratedManifestPrimitive(
                    primitive.Name,
                    primitive.Renderer,
                    primitive.ToolName))
                .ToArray(),
            module.Diagnostics);
    }

    private static void CleanPreviousGeneratedFiles(string outputRoot, string manifestPath)
    {
        if (!File.Exists(manifestPath))
        {
            Console.WriteLine("No existing generated manifest found; --clean has nothing to remove.");
            return;
        }

        var manifest = JsonSerializer.Deserialize<GeneratedManifest>(File.ReadAllText(manifestPath), JsonOptions);
        if (manifest is null)
        {
            Console.WriteLine("Existing generated manifest could not be read; --clean skipped.");
            return;
        }

        foreach (var file in manifest.SourceFiles)
        {
            var path = ResolveUnder(outputRoot, file.RelativePath);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static string ResolveUnder(string root, string relativePath)
    {
        if (Path.IsPathRooted(relativePath))
        {
            throw new IOException($"Generated relative path '{relativePath}' must not be rooted.");
        }

        var fullRoot = Path.GetFullPath(root);
        var normalizedRelative = relativePath
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, normalizedRelative));
        var rootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar)
            ? fullRoot
            : $"{fullRoot}{Path.DirectorySeparatorChar}";

        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException($"Generated relative path '{relativePath}' escapes output directory '{fullRoot}'.");
        }

        return fullPath;
    }

    private static bool ShouldEmitVariant(string workflowVariant, WorkflowVariantSelection selection)
    {
        return selection == WorkflowVariantSelection.All
            || string.Equals(workflowVariant, selection.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static void PrintDiagnostics(IReadOnlyList<DefinitionDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            var location = diagnostic.SourcePath is null
                ? ""
                : diagnostic.Line is null
                    ? $"{diagnostic.SourcePath}: "
                    : $"{diagnostic.SourcePath}({diagnostic.Line},{diagnostic.Column}): ";
            Console.Error.WriteLine($"{location}{diagnostic.Severity.ToString().ToLowerInvariant()} {diagnostic.Code}: {diagnostic.Message}");
        }
    }

    private static void PrintSummary(
        CompiledCapabilityModule module,
        IReadOnlyList<OutputFile> files,
        string manifestPath,
        bool dryRun)
    {
        var action = dryRun ? "Would write" : "Wrote";
        Console.WriteLine($"{action} {files.Count} generated file(s) for module '{module.Bundle.ModuleId}'.");
        Console.WriteLine($"Manifest: {manifestPath}");
        Console.WriteLine($"Frames: {module.FrameComponents.Count}; tools: {module.ToolComponents.Count}; primitives: {module.InteractionPrimitives.Count}.");
    }

    private static bool IsHelp(string value)
    {
        return string.Equals(value, "--help", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "-h", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "help", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
        Capability Frame command line tooling.

        Usage:
          capability-frame compile --input <workflow.yaml> --out <generated-dir> [options]

        Commands:
          compile    Compile a declarative YAML workflow into deterministic C# source files.

        Run 'capability-frame compile --help' for compile options.
        """);
    }

    private static void PrintCompileHelp()
    {
        Console.WriteLine("""
        Usage:
          capability-frame compile --input <workflow.yaml> --out <generated-dir> [options]

        Required:
          --input, -i <path>              Root YAML workflow/module file.
          --out, -o <path>                Directory that will receive generated source files.

        Options:
          --variant <all|runtime|debug>   Source variant to emit. Default: all.
          --assembly <path>               Assembly to load for type-bound reducers, hooks, validators, or frames. Repeatable.
          --namespace <name>              Namespace for the generated registration extension.
          --registration-namespace <name> Alias for --namespace.
          --registration-class <name>     Class name for the generated registration extension.
          --no-registration               Do not emit the builder registration extension.
          --manifest <path>               Manifest path. Default: <out>/capability-frame.generated.json.
          --clean                         Delete files listed in the previous manifest before writing.
          --fail-on-warning               Return non-zero if diagnostics include warnings.
          --dry-run                       Compile and print the summary without writing files.
          --help, -h                      Show help.

        Notes:
          Provider keys, IInferenceProvider registrations, stores, and host-only services stay in application DI.
          The tool writes source files; your project still compiles them through the normal .NET build.
        """);
    }
}

internal sealed record OutputFile(
    string RelativePath,
    string Contents,
    string SourceKind,
    string WorkflowVariant);

internal sealed record GeneratedManifest(
    string Schema,
    string ModuleId,
    string BundleHash,
    string SourcePath,
    DateTimeOffset GeneratedAt,
    string Variant,
    bool RegistrationEmitted,
    IReadOnlyList<GeneratedManifestFile> SourceFiles,
    IReadOnlyList<GeneratedManifestFrame> Frames,
    IReadOnlyList<GeneratedManifestTool> Tools,
    IReadOnlyList<GeneratedManifestPrimitive> InteractionPrimitives,
    IReadOnlyList<DefinitionDiagnostic> Diagnostics);

internal sealed record GeneratedManifestFile(
    string RelativePath,
    string SourceKind,
    string WorkflowVariant);

internal sealed record GeneratedManifestFrame(
    string Id,
    string WorkItemKind,
    string Namespace,
    string ClassName,
    string ArtifactKind);

internal sealed record GeneratedManifestTool(
    string Name,
    string Namespace,
    string ClassName,
    string? SkillRef,
    string? BindingType);

internal sealed record GeneratedManifestPrimitive(
    string Name,
    string Renderer,
    string ToolName);

internal enum WorkflowVariantSelection
{
    All,
    Runtime,
    Debug
}

internal sealed class CompileCommandOptions
{
    public required string InputPath { get; init; }
    public required string OutputPath { get; init; }
    public WorkflowVariantSelection Variant { get; init; } = WorkflowVariantSelection.All;
    public IReadOnlyList<string> AssemblyPaths { get; init; } = [];
    public string? RegistrationNamespace { get; init; }
    public string? RegistrationClassName { get; init; }
    public bool EmitRegistration { get; init; } = true;
    public string? ManifestPath { get; init; }
    public bool Clean { get; init; }
    public bool FailOnWarning { get; init; }
    public bool DryRun { get; init; }

    public static ParseResult Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return new ParseResult(null, "Missing compile options.");
        }

        string? input = null;
        string? output = null;
        var variant = WorkflowVariantSelection.All;
        var assemblyPaths = new List<string>();
        string? registrationNamespace = null;
        string? registrationClass = null;
        string? manifestPath = null;
        var emitRegistration = true;
        var clean = false;
        var failOnWarning = false;
        var dryRun = false;

        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            var split = SplitOption(arg);
            var name = split.Name;
            var inlineValue = split.Value;

            switch (name)
            {
                case "--input":
                case "-i":
                    input = ReadValue(args, ref index, inlineValue, name);
                    break;
                case "--out":
                case "-o":
                    output = ReadValue(args, ref index, inlineValue, name);
                    break;
                case "--variant":
                    var rawVariant = ReadValue(args, ref index, inlineValue, name);
                    if (!Enum.TryParse<WorkflowVariantSelection>(rawVariant, ignoreCase: true, out variant))
                    {
                        return new ParseResult(null, $"Unknown variant '{rawVariant}'. Expected all, runtime, or debug.");
                    }

                    break;
                case "--assembly":
                    assemblyPaths.Add(ReadValue(args, ref index, inlineValue, name));
                    break;
                case "--namespace":
                case "--registration-namespace":
                    registrationNamespace = ReadValue(args, ref index, inlineValue, name);
                    break;
                case "--registration-class":
                    registrationClass = ReadValue(args, ref index, inlineValue, name);
                    break;
                case "--manifest":
                    manifestPath = ReadValue(args, ref index, inlineValue, name);
                    break;
                case "--no-registration":
                    emitRegistration = false;
                    break;
                case "--clean":
                    clean = true;
                    break;
                case "--fail-on-warning":
                    failOnWarning = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                default:
                    return new ParseResult(null, $"Unknown option '{arg}'.");
            }
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            return new ParseResult(null, "--input is required.");
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            return new ParseResult(null, "--out is required.");
        }

        if (!File.Exists(input))
        {
            return new ParseResult(null, $"Input file '{input}' does not exist.");
        }

        foreach (var assemblyPath in assemblyPaths)
        {
            if (!File.Exists(assemblyPath))
            {
                return new ParseResult(null, $"Assembly '{assemblyPath}' does not exist.");
            }
        }

        return new ParseResult(
            new CompileCommandOptions
            {
                InputPath = input,
                OutputPath = output,
                Variant = variant,
                AssemblyPaths = assemblyPaths,
                RegistrationNamespace = registrationNamespace,
                RegistrationClassName = registrationClass,
                EmitRegistration = emitRegistration,
                ManifestPath = manifestPath,
                Clean = clean,
                FailOnWarning = failOnWarning,
                DryRun = dryRun
            },
            null);
    }

    private static (string Name, string? Value) SplitOption(string arg)
    {
        var equalsIndex = arg.IndexOf('=', StringComparison.Ordinal);
        return equalsIndex < 0
            ? (arg, null)
            : (arg[..equalsIndex], arg[(equalsIndex + 1)..]);
    }

    private static string ReadValue(
        IReadOnlyList<string> args,
        ref int index,
        string? inlineValue,
        string optionName)
    {
        if (!string.IsNullOrWhiteSpace(inlineValue))
        {
            return inlineValue;
        }

        if (index + 1 >= args.Count)
        {
            throw new ArgumentException($"{optionName} requires a value.");
        }

        index++;
        return args[index];
    }

    public sealed record ParseResult(
        CompileCommandOptions? Options,
        string? Error);
}
