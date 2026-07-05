using System.Reflection;
using CapabilityFrame.Framework.Abstractions.Artifacts;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Reducers;

namespace CapabilityFrame.Framework.Runtime.Execution;

internal sealed class FrameDefinitionInvoker
{
    private readonly ICapabilityFrameDefinition _definition;
    private readonly Type _contextType;
    private readonly Type _outputType;

    public FrameDefinitionInvoker(ICapabilityFrameDefinition definition)
    {
        _definition = definition;
        _contextType = definition.ContextType;
        _outputType = definition.OutputType;
    }

    public object BuildContext(FrameExecutionContext context)
    {
        return InvokeRequired("BuildContext", [typeof(FrameExecutionContext)], [context]);
    }

    public PromptSpec BuildPrompt(object localContext)
    {
        return (PromptSpec)InvokeRequired("BuildPrompt", [_contextType], [localContext]);
    }

    public ReducerResult Reduce(FrameReductionContext context, ModelArtifact artifactEnvelope, object output)
    {
        if (!_outputType.IsInstanceOfType(output))
        {
            throw new InvalidOperationException(
                $"Frame '{_definition.Id}' expected output '{_outputType.Name}' but received '{output.GetType().Name}'.");
        }

        var artifactType = typeof(ValidatedArtifact<>).MakeGenericType(_outputType);
        var artifact = Activator.CreateInstance(artifactType, artifactEnvelope, output)
            ?? throw new InvalidOperationException($"Could not create validated artifact for '{_outputType.Name}'.");
        var reduce = _definition.GetType()
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SingleOrDefault(method =>
            {
                if (!string.Equals(method.Name, "Reduce", StringComparison.Ordinal))
                {
                    return false;
                }

                var parameters = method.GetParameters();
                return parameters.Length == 2
                    && parameters[0].ParameterType == typeof(FrameReductionContext)
                    && parameters[1].ParameterType == artifactType;
            })
            ?? throw new InvalidOperationException($"Frame '{_definition.Id}' has no compatible Reduce method.");

        return (ReducerResult)(reduce.Invoke(_definition, [context, artifact])
            ?? throw new InvalidOperationException($"Frame '{_definition.Id}' returned null reducer result."));
    }

    private object InvokeRequired(
        string methodName,
        IReadOnlyList<Type> parameterTypes,
        IReadOnlyList<object> arguments)
    {
        var method = _definition.GetType().GetMethod(
            methodName,
            BindingFlags.Public | BindingFlags.Instance,
            parameterTypes.ToArray())
            ?? throw new InvalidOperationException($"Frame '{_definition.Id}' has no compatible {methodName} method.");

        return method.Invoke(_definition, arguments.ToArray())
            ?? throw new InvalidOperationException($"Frame '{_definition.Id}' returned null from {methodName}.");
    }
}
