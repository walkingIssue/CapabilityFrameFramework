using CapabilityFrame.Framework.Runtime.Builder;

namespace CapabilityFrame.Framework.Runtime.Actors;

public static class InferenceProviderFrameActorBuilderExtensions
{
    public static ICapabilityFrameBuilder AddInferenceProviderActor(
        this ICapabilityFrameBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddActor<InferenceProviderFrameActor>();
    }
}
