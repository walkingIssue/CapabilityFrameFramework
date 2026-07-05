namespace CapabilityFrame.Framework.StandardFrames.ClarifyMissingIntent;

public sealed record MissingIntentContext(
    string? QuestionNodeId,
    string QuestionKind,
    string Prompt,
    IReadOnlyList<string> AllowedPrimitiveNames);

