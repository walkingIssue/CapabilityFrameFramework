using CapabilityFrame.Framework.Abstractions.Graph;
using CapabilityFrame.Framework.Abstractions.Sessions;
using CapabilityFrame.Framework.Abstractions.Tracing;
using CapabilityFrame.Framework.Abstractions.WorkItems;

namespace CapabilityFrame.Framework.Abstractions.ReadModels;

public sealed record ReadModelKey(
    string Name,
    string ScopeId);

public sealed record ReadModelPatch(
    ReadModelKey Key,
    string Operation,
    string PayloadJson,
    IReadOnlyList<TraceSubject> Causes);

public sealed record ReadModelSnapshot(
    ReadModelKey Key,
    string PayloadJson,
    int Revision,
    DateTimeOffset UpdatedAt);

public sealed record ReadModelMaterializationContext(
    FrameworkSession Session,
    GraphSnapshot Graph,
    IReadOnlyList<WorkItem> OpenWorkItems,
    IReadOnlyList<TraceRecord> Trace);

public interface IReadModelMaterializer
{
    string Id { get; }

    ValueTask<IReadOnlyList<ReadModelPatch>> MaterializeAsync(
        ReadModelMaterializationContext context,
        CancellationToken cancellationToken = default);
}
