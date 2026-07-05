using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Graph;

namespace CapabilityFrame.Framework.Core.Serialization;

public interface IGraphPayloadJson
{
    string Serialize<TPayload>(TPayload payload)
        where TPayload : IGraphPayload;

    TPayload Deserialize<TPayload>(string payloadJson)
        where TPayload : IGraphPayload;
}

public sealed class GraphPayloadJson : IGraphPayloadJson
{
    public static JsonSerializerOptions DefaultOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private readonly JsonSerializerOptions _options;

    public GraphPayloadJson(JsonSerializerOptions? options = null)
    {
        _options = options ?? DefaultOptions;
    }

    public string Serialize<TPayload>(TPayload payload)
        where TPayload : IGraphPayload
    {
        return JsonSerializer.Serialize(payload, _options);
    }

    public TPayload Deserialize<TPayload>(string payloadJson)
        where TPayload : IGraphPayload
    {
        return JsonSerializer.Deserialize<TPayload>(payloadJson, _options)
            ?? throw new InvalidOperationException($"Payload JSON could not be deserialized as {typeof(TPayload).Name}.");
    }
}

