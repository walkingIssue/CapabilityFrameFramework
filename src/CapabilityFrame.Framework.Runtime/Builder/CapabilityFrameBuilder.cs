using CapabilityFrame.Framework.Abstractions.Flow;
using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Hooks;
using CapabilityFrame.Framework.Abstractions.ReadModels;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.Validation;
using CapabilityFrame.Framework.Core.Validation;
using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Actors;
using CapabilityFrame.Framework.Runtime.Interactions;
using CapabilityFrame.Framework.Runtime.Stores;
using Microsoft.Extensions.DependencyInjection;

namespace CapabilityFrame.Framework.Runtime.Builder;

public interface ICapabilityFrameBuilder
{
    ICapabilityFrameBuilder UseInMemoryStores();
    ICapabilityFrameBuilder UseRuntimeStore(IRuntimeStore store);
    ICapabilityFrameBuilder AddFrame<TFrame>()
        where TFrame : class, ICapabilityFrameDefinition;
    ICapabilityFrameBuilder AddFrame(ICapabilityFrameDefinition frame);
    ICapabilityFrameBuilder AddFlowRule<TFlowRule>()
        where TFlowRule : class, IFrameFlowRule;
    ICapabilityFrameBuilder AddFlowRule(IFrameFlowRule rule);
    ICapabilityFrameBuilder AddTraceHook<TTraceHook>()
        where TTraceHook : class, ITraceHook;
    ICapabilityFrameBuilder AddTraceHook(ITraceHook hook);
    ICapabilityFrameBuilder AddRuntimeHook<TRuntimeHook>()
        where TRuntimeHook : class, IRuntimeHook;
    ICapabilityFrameBuilder AddRuntimeHook(IRuntimeHook hook);
    ICapabilityFrameBuilder AddReadModelMaterializer<TMaterializer>()
        where TMaterializer : class, IReadModelMaterializer;
    ICapabilityFrameBuilder AddReadModelMaterializer(IReadModelMaterializer materializer);
    ICapabilityFrameBuilder AddActor<TActor>()
        where TActor : class, IFrameActor;
    ICapabilityFrameBuilder AddActor(IFrameActor actor);
    ICapabilityFrameBuilder DecorateActors(Func<IFrameActor, IFrameActor> decorator);
    ICapabilityFrameBuilder AddOutputValidator<TValidator>()
        where TValidator : class, IOutputValidator;
    ICapabilityFrameBuilder AddOutputValidator(IOutputValidator validator);
    ICapabilityFrameBuilder AddInteractionSubmissionReducer<TReducer>()
        where TReducer : class, IInteractionSubmissionReducer;
    ICapabilityFrameBuilder AddInteractionSubmissionReducer(IInteractionSubmissionReducer reducer);
    ICapabilityFrameBuilder AddModule(ICapabilityFrameModule module);
    ICapabilityFrameRuntime Build(IServiceProvider? serviceProvider = null);
}

public interface ICapabilityFrameModule
{
    void Configure(ICapabilityFrameBuilder builder);
}

public sealed class CapabilityFrameBuilder : ICapabilityFrameBuilder
{
    private readonly List<Func<IServiceProvider?, ICapabilityFrameDefinition>> _frameFactories = [];
    private readonly List<Func<IServiceProvider?, IFrameFlowRule>> _flowRuleFactories = [];
    private readonly List<Func<IServiceProvider?, ITraceHook>> _traceHookFactories = [];
    private readonly List<Func<IServiceProvider?, IRuntimeHook>> _runtimeHookFactories = [];
    private readonly List<Func<IServiceProvider?, IReadModelMaterializer>> _readModelFactories = [];
    private readonly List<Func<IServiceProvider?, IFrameActor>> _actorFactories = [];
    private readonly List<Func<IFrameActor, IFrameActor>> _actorDecorators = [];
    private readonly List<Func<IServiceProvider?, IOutputValidator>> _outputValidatorFactories =
    [
        _ => new InteractionSpecOutputValidator()
    ];
    private readonly List<Func<IServiceProvider?, IInteractionSubmissionReducer>> _submissionReducerFactories = [];
    private Func<IServiceProvider?, IRuntimeStore>? _storeFactory;

    public ICapabilityFrameBuilder UseInMemoryStores()
    {
        _storeFactory = _ => new InMemoryRuntimeStore();
        return this;
    }

    public ICapabilityFrameBuilder UseRuntimeStore(IRuntimeStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _storeFactory = _ => store;
        return this;
    }

    public ICapabilityFrameBuilder AddFrame<TFrame>()
        where TFrame : class, ICapabilityFrameDefinition
    {
        _frameFactories.Add(serviceProvider => CreateInstance<TFrame>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddFrame(ICapabilityFrameDefinition frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frameFactories.Add(_ => frame);
        return this;
    }

    public ICapabilityFrameBuilder AddFlowRule<TFlowRule>()
        where TFlowRule : class, IFrameFlowRule
    {
        _flowRuleFactories.Add(serviceProvider => CreateInstance<TFlowRule>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddFlowRule(IFrameFlowRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _flowRuleFactories.Add(_ => rule);
        return this;
    }

    public ICapabilityFrameBuilder AddTraceHook<TTraceHook>()
        where TTraceHook : class, ITraceHook
    {
        _traceHookFactories.Add(serviceProvider => CreateInstance<TTraceHook>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddTraceHook(ITraceHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        _traceHookFactories.Add(_ => hook);
        return this;
    }

    public ICapabilityFrameBuilder AddRuntimeHook<TRuntimeHook>()
        where TRuntimeHook : class, IRuntimeHook
    {
        _runtimeHookFactories.Add(serviceProvider => CreateInstance<TRuntimeHook>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddRuntimeHook(IRuntimeHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        _runtimeHookFactories.Add(_ => hook);
        return this;
    }

    public ICapabilityFrameBuilder AddReadModelMaterializer<TMaterializer>()
        where TMaterializer : class, IReadModelMaterializer
    {
        _readModelFactories.Add(serviceProvider => CreateInstance<TMaterializer>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddReadModelMaterializer(IReadModelMaterializer materializer)
    {
        ArgumentNullException.ThrowIfNull(materializer);
        _readModelFactories.Add(_ => materializer);
        return this;
    }

    public ICapabilityFrameBuilder AddActor<TActor>()
        where TActor : class, IFrameActor
    {
        _actorFactories.Add(serviceProvider => CreateInstance<TActor>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddActor(IFrameActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        _actorFactories.Add(_ => actor);
        return this;
    }

    public ICapabilityFrameBuilder DecorateActors(Func<IFrameActor, IFrameActor> decorator)
    {
        ArgumentNullException.ThrowIfNull(decorator);
        _actorDecorators.Add(decorator);
        return this;
    }

    public ICapabilityFrameBuilder AddOutputValidator<TValidator>()
        where TValidator : class, IOutputValidator
    {
        _outputValidatorFactories.Add(serviceProvider => CreateInstance<TValidator>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddOutputValidator(IOutputValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _outputValidatorFactories.Add(_ => validator);
        return this;
    }

    public ICapabilityFrameBuilder AddInteractionSubmissionReducer<TReducer>()
        where TReducer : class, IInteractionSubmissionReducer
    {
        _submissionReducerFactories.Add(serviceProvider => CreateInstance<TReducer>(serviceProvider));
        return this;
    }

    public ICapabilityFrameBuilder AddInteractionSubmissionReducer(IInteractionSubmissionReducer reducer)
    {
        ArgumentNullException.ThrowIfNull(reducer);
        _submissionReducerFactories.Add(_ => reducer);
        return this;
    }

    public ICapabilityFrameBuilder AddModule(ICapabilityFrameModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        module.Configure(this);
        return this;
    }

    public ICapabilityFrameRuntime Build(IServiceProvider? serviceProvider = null)
    {
        if (_storeFactory is null)
        {
            throw new InvalidOperationException(
                "Capability frame runtime stores are not configured. Call UseInMemoryStores() or configure a store package before Build().");
        }

        var frames = _frameFactories.Select(factory => factory(serviceProvider)).ToArray();
        var flowRules = _flowRuleFactories.Select(factory => factory(serviceProvider)).ToArray();
        var traceHooks = _traceHookFactories.Select(factory => factory(serviceProvider)).ToArray();
        var runtimeHooks = _runtimeHookFactories.Select(factory => factory(serviceProvider)).ToArray();
        var readModelMaterializers = _readModelFactories.Select(factory => factory(serviceProvider)).ToArray();
        var actors = _actorFactories
            .Select(factory => ApplyActorDecorators(factory(serviceProvider)))
            .ToArray();
        var outputValidators = _outputValidatorFactories.Select(factory => factory(serviceProvider)).ToArray();
        var submissionReducers = _submissionReducerFactories.Select(factory => factory(serviceProvider)).ToArray();
        var store = _storeFactory(serviceProvider);

        RuntimeRegistrationValidator.Validate(frames, flowRules, traceHooks, runtimeHooks, readModelMaterializers, actors, outputValidators, submissionReducers);

        return CapabilityFrameRuntime.FromRegistrations(
            frames,
            flowRules,
            traceHooks,
            runtimeHooks,
            readModelMaterializers,
            actors,
            outputValidators,
            submissionReducers,
            store);
    }

    private static T CreateInstance<T>(IServiceProvider? serviceProvider)
        where T : class
    {
        return serviceProvider is null
            ? Activator.CreateInstance<T>()
            : ActivatorUtilities.CreateInstance<T>(serviceProvider);
    }

    private IFrameActor ApplyActorDecorators(IFrameActor actor)
    {
        var decorated = actor;
        foreach (var decorator in _actorDecorators)
        {
            decorated = decorator(decorated);
            ArgumentNullException.ThrowIfNull(decorated);
        }

        return decorated;
    }
}
