using CapabilityFrame.Framework.Abstractions.Graph;

namespace CapabilityFrame.Framework.StandardFrames.Payloads;

public sealed record OpenQuestionPayload(
    string QuestionKind,
    string Prompt,
    string? Target = null)
    : IGraphPayload
{
    public static string Kind => "open_question";
    public static string SchemaVersion => "v1";
}

