using CapabilityFrame.Framework.Runtime.Builder;

namespace CapabilityFrame.Framework.Runtime.Actors;

public static class ModelClientFrameActorBuilderExtensions
{
    public static ICapabilityFrameBuilder AddModelClientActor(
        this ICapabilityFrameBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddActor<ModelClientFrameActor>();
    }
}
