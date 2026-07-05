namespace CapabilityFrame.Framework.Runtime.Actors;

public sealed class ScriptedFrameActor : IFrameActor
{
    private readonly Queue<ScriptedFrameActorStep> _steps = new();

    public ScriptedFrameActor(string id = "scripted_actor")
    {
        Id = id;
    }

    public string Id { get; }

    public ScriptedFrameActor Add(
        string workItemKind,
        object output,
        IReadOnlyDictionary<string, string>? traceAttributes = null)
    {
        _steps.Enqueue(new ScriptedFrameActorStep(workItemKind, output, traceAttributes ?? new Dictionary<string, string>()));
        return this;
    }

    public bool CanHandle(FrameActorContext context)
    {
        return _steps.TryPeek(out var step)
            && string.Equals(step.WorkItemKind, context.WorkItem.Kind, StringComparison.Ordinal)
            && context.OutputType.IsInstanceOfType(step.Output);
    }

    public ValueTask<FrameActorResult> ExecuteAsync(
        FrameActorContext context,
        CancellationToken cancellationToken = default)
    {
        if (!CanHandle(context))
        {
            throw new InvalidOperationException(
                $"Scripted actor '{Id}' has no next output for work item '{context.WorkItem.Kind}'.");
        }

        var step = _steps.Dequeue();
        return ValueTask.FromResult(new FrameActorResult(
            step.Output,
            TraceAttributes: step.TraceAttributes));
    }
}

public sealed record ScriptedFrameActorStep(
    string WorkItemKind,
    object Output,
    IReadOnlyDictionary<string, string> TraceAttributes);
