using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.Validation;

public sealed record OutputValidationContext(
    FrameworkSession Session,
    CapabilityFrameEnvelope Frame,
    WorkItem WorkItem,
    GraphSnapshot Graph,
    OutputContract OutputContract,
    object Output,
    string RawJson,
    string NormalizedJson);

public sealed record OutputValidationIssue(
    string Code,
    string Message,
    string? Path = null,
    OutputValidationSeverity Severity = OutputValidationSeverity.Error);

public enum OutputValidationSeverity
{
    Info,
    Warning,
    Error
}

public sealed record OutputValidationResult(
    IReadOnlyList<OutputValidationIssue> Issues)
{
    public bool IsValid => Issues.All(issue => issue.Severity != OutputValidationSeverity.Error);

    public static OutputValidationResult Valid { get; } = new([]);
}

public interface IOutputValidator
{
    string Id { get; }
    Type OutputType { get; }

    ValueTask<OutputValidationResult> ValidateAsync(
        OutputValidationContext context,
        CancellationToken cancellationToken = default);
}

public abstract class OutputValidator<TOutput> : IOutputValidator
    where TOutput : IFrameOutput
{
    public abstract string Id { get; }
    public Type OutputType => typeof(TOutput);

    public ValueTask<OutputValidationResult> ValidateAsync(
        OutputValidationContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Output is not TOutput output)
        {
            return ValueTask.FromResult(new OutputValidationResult(
            [
                new OutputValidationIssue(
                    "output_type_mismatch",
                    $"Expected output type '{typeof(TOutput).Name}' but received '{context.Output.GetType().Name}'.")
            ]));
        }

        return ValidateAsync(context, output, cancellationToken);
    }

    protected abstract ValueTask<OutputValidationResult> ValidateAsync(
        OutputValidationContext context,
        TOutput output,
        CancellationToken cancellationToken);
}
