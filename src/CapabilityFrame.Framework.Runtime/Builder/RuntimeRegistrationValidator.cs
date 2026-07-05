using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.Validation;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Interactions;

namespace CapabilityFrame.Framework.Runtime.Builder;

internal static class RuntimeRegistrationValidator
{
    public static void Validate(
        IReadOnlyList<ICapabilityFrameDefinition> frames,
        IReadOnlyList<IFrameFlowRule> flowRules,
        IReadOnlyList<ITraceHook> traceHooks,
        IReadOnlyList<IRuntimeHook> runtimeHooks,
        IReadOnlyList<IReadModelMaterializer> readModelMaterializers,
        IReadOnlyList<IFrameActor> actors,
        IReadOnlyList<IOutputValidator> outputValidators,
        IReadOnlyList<IInteractionSubmissionReducer> submissionReducers)
    {
        RequireUnique(
            frames,
            frame => frame.WorkItemKind,
            "work item kind");
        RequireUnique(
            frames,
            frame => frame.Id,
            "frame id");
        RequireUnique(
            flowRules,
            rule => rule.Id,
            "flow rule id");
        RequireUnique(
            traceHooks,
            hook => hook.Id,
            "trace hook id");
        RequireUnique(
            runtimeHooks,
            hook => hook.Id,
            "runtime hook id");
        RequireUnique(
            readModelMaterializers,
            materializer => materializer.Id,
            "read model materializer id");
        RequireUnique(
            actors,
            actor => actor.Id,
            "actor id");
        RequireUnique(
            outputValidators,
            validator => validator.Id,
            "output validator id");
        RequireUnique(
            submissionReducers,
            reducer => reducer.Id,
            "interaction submission reducer id");

        foreach (var frame in frames)
        {
            if (string.IsNullOrWhiteSpace(frame.WorkItemKind))
            {
                throw new InvalidOperationException($"Frame '{frame.GetType().FullName}' has no work item kind.");
            }

            if (string.IsNullOrWhiteSpace(frame.Id))
            {
                throw new InvalidOperationException($"Frame '{frame.GetType().FullName}' has no id.");
            }
        }

        foreach (var hook in runtimeHooks)
        {
            if (hook.Phases.Count == 0)
            {
                throw new InvalidOperationException($"Runtime hook '{hook.Id}' must declare at least one phase.");
            }
        }

        foreach (var validator in outputValidators)
        {
            if (!typeof(CapabilityFrame.Framework.Abstractions.Frames.IFrameOutput).IsAssignableFrom(validator.OutputType))
            {
                throw new InvalidOperationException(
                    $"Output validator '{validator.Id}' must target a type that implements IFrameOutput.");
            }
        }
    }

    private static void RequireUnique<T>(
        IReadOnlyList<T> items,
        Func<T, string> keySelector,
        string label)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            var key = keySelector(item);
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new InvalidOperationException($"Registered {typeof(T).Name} has an empty {label}.");
            }

            if (!seen.Add(key))
            {
                throw new InvalidOperationException($"Duplicate {label} '{key}' is registered.");
            }
        }
    }
}
