using System.Text.Json;
using CapabilityFrame.Framework.Abstractions.Interactions;
using CapabilityFrame.Framework.Abstractions.Validation;

namespace CapabilityFrame.Framework.Core.Validation;

public sealed class InteractionSpecOutputValidator : OutputValidator<InteractionSpecOutput>
{
    public override string Id => "interaction_spec_output";

    protected override ValueTask<OutputValidationResult> ValidateAsync(
        OutputValidationContext context,
        InteractionSpecOutput output,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var issues = new List<OutputValidationIssue>();
        if (string.IsNullOrWhiteSpace(output.Intent))
        {
            issues.Add(new OutputValidationIssue(
                "interaction_intent_required",
                "Interaction output must declare a non-empty intent.",
                "intent"));
        }

        if (context.OutputContract.RequiresStoredInteractionSpec && output.Components.Count == 0)
        {
            issues.Add(new OutputValidationIssue(
                "interaction_components_required",
                "Interaction output must contain at least one component when the contract requires a stored interaction spec.",
                "components"));
        }

        var allowedPrimitives = new HashSet<string>(
            context.OutputContract.AllowedPrimitiveNames,
            StringComparer.Ordinal);
        var componentIds = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < output.Components.Count; index++)
        {
            var component = output.Components[index];
            var path = $"components[{index}]";
            if (string.IsNullOrWhiteSpace(component.Id))
            {
                issues.Add(new OutputValidationIssue(
                    "interaction_component_id_required",
                    "Interaction component id is required.",
                    $"{path}.id"));
            }
            else if (!componentIds.Add(component.Id))
            {
                issues.Add(new OutputValidationIssue(
                    "interaction_component_id_duplicate",
                    $"Interaction component id '{component.Id}' is duplicated.",
                    $"{path}.id"));
            }

            if (string.IsNullOrWhiteSpace(component.PrimitiveName))
            {
                issues.Add(new OutputValidationIssue(
                    "interaction_primitive_required",
                    "Interaction component primitive name is required.",
                    $"{path}.primitiveName"));
            }
            else if (!allowedPrimitives.Contains(component.PrimitiveName))
            {
                issues.Add(new OutputValidationIssue(
                    "interaction_primitive_not_allowed",
                    $"Primitive '{component.PrimitiveName}' is not allowed by output contract '{context.OutputContract.ArtifactKind}'.",
                    $"{path}.primitiveName"));
            }

            if (!IsJsonObject(component.ParamsJson))
            {
                issues.Add(new OutputValidationIssue(
                    "interaction_params_invalid_json",
                    "Interaction component params must be a valid JSON object.",
                    $"{path}.paramsJson"));
            }
        }

        return ValueTask.FromResult(issues.Count == 0
            ? OutputValidationResult.Valid
            : new OutputValidationResult(issues));
    }

    private static bool IsJsonObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
