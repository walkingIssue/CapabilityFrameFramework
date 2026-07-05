using CapabilityFrame.Framework.Abstractions.Frames;
using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Reducers;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Runtime.Interactions;

public sealed record SubmitInteractionRequest(
    string SessionId,
    string InteractionSpecId,
    string PayloadJson,
    int Revision);

public sealed record InteractionSubmissionContext(
    FrameworkSession Session,
    CapabilityFrameEnvelope Frame,
    WorkItem WorkItem,
    GraphSnapshot Graph,
    InteractionSpec InteractionSpec,
    UserSubmission Submission);

public interface IInteractionSubmissionReducer
{
    string Id { get; }
    bool CanReduce(InteractionSubmissionContext context);

    ValueTask<ReducerResult> ReduceAsync(
        InteractionSubmissionContext context,
        CancellationToken cancellationToken = default);
}
