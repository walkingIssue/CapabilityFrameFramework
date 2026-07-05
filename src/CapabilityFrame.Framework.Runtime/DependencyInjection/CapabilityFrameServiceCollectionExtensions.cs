using CapabilityFrame.Framework.Runtime;
using CapabilityFrame.Framework.Runtime.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CapabilityFrame.Framework.Runtime.DependencyInjection;

public static class CapabilityFrameServiceCollectionExtensions
{
    public static IServiceCollection AddCapabilityFrameRuntime(
        this IServiceCollection services,
        Action<ICapabilityFrameBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var builder = CapabilityFrameRuntime.CreateBuilder();
        configure(builder);

        services.AddSingleton<ICapabilityFrameRuntime>(serviceProvider =>
            builder.Build(serviceProvider));

        return services;
    }
}
