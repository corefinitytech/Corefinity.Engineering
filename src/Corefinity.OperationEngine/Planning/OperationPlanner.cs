using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.Domain.Operations;

namespace Corefinity.OperationEngine.Planning;

/// <summary>The accepted interpretation behind a confirmed attribute value, and its sources as text.</summary>
public sealed record ValueBasis(InterpretationId? InterpretationId, string Sources);

/// <summary>Planning input: confirmed data, links, mappings and the latest snapshot of each linked model.</summary>
public sealed record PlanningInput(
    IReadOnlyCollection<EngineeringEntity> Entities,
    IReadOnlyCollection<ModelReference> References,
    IReadOnlyCollection<ParameterMapping> Mappings,
    IReadOnlyDictionary<RevitModelId, ModelSnapshot> LatestSnapshots,
    IReadOnlyCollection<ModelOperation> Operations,
    Func<EngineeringEntity, AttributeKey, ValueBasis> Basis);

/// <summary>One line of the plan: a proposal, or why an attribute cannot be written.</summary>
public sealed record PlanItem(string EntityTag, string AttributeKey, string ParameterName, OperationProposal? Proposal, string Note);

/// <summary>
/// Compares confirmed attribute values with the latest model snapshot and proposes a change wherever a mapped text
/// parameter differs (§15 step 8). Pure: it reads, decides and returns; the caller persists proposals (D-027).
/// </summary>
public static class OperationPlanner
{
    public static IReadOnlyList<PlanItem> Plan(PlanningInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var entities = input.Entities.ToDictionary(e => e.Id);
        var items = new List<PlanItem>();
        foreach (var reference in input.References.Where(r => r.IsLinked).OrderBy(r => entities.GetValueOrDefault(r.EngineeringEntityId)?.NormalizedTag, StringComparer.Ordinal))
        {
            if (!entities.TryGetValue(reference.EngineeringEntityId, out var entity))
            {
                continue;
            }

            foreach (var mapping in input.Mappings.OrderBy(m => m.AttributeKey.Value, StringComparer.Ordinal))
            {
                var attribute = entity.FindAttribute(mapping.AttributeKey);
                if (attribute is null)
                {
                    continue; // nothing confirmed for this attribute
                }

                items.Add(PlanOne(input, reference, entity, mapping, attribute));
            }
        }

        return items;
    }

    private static PlanItem PlanOne(PlanningInput input, ModelReference reference, EngineeringEntity entity, ParameterMapping mapping, AttributeEntry attribute)
    {
        var newValue = attribute.Value.ToString();
        PlanItem Note(string note) => new(entity.Tag.Value, mapping.AttributeKey.Value, mapping.ParameterName, null, note);

        if (reference.Status == ModelReferenceStatus.Missing)
        {
            return Note("The linked element is missing from the latest snapshot.");
        }

        if (!input.LatestSnapshots.TryGetValue(reference.RevitModelId, out var snapshot) || snapshot.FindElement(reference.ElementUniqueId) is not { } element)
        {
            return Note("The linked element is not in the latest snapshot. Request a new snapshot.");
        }

        var parameter = element.FindParameter(mapping.ParameterName);
        if (parameter is null)
        {
            return Note($"The element has no parameter '{mapping.ParameterName}'.");
        }

        if (!parameter.IsWritableText)
        {
            return Note(parameter.IsAmbiguous
                ? $"More than one parameter is named '{mapping.ParameterName}'."
                : $"'{mapping.ParameterName}' is not a writable text project or shared parameter.");
        }

        if (newValue.Length > ModelOperation.ValueMaxLength)
        {
            return Note("The value is too long for a parameter.");
        }

        if (string.Equals(parameter.Value ?? string.Empty, newValue, StringComparison.Ordinal))
        {
            return Note("Already in the model.");
        }

        var sameTarget = input.Operations.Where(o => o.ModelReferenceId == reference.Id && o.ParameterName == mapping.ParameterName).ToList();
        if (sameTarget.Any(o => o.IsOpen))
        {
            return Note("An operation for this parameter is already open.");
        }

        // Revit already confirmed this value after the snapshot was taken; the snapshot is simply older than the change.
        if (sameTarget.Any(o => o.Status == OperationStatus.Completed && o.CompletedAtUtc > snapshot.CapturedAtUtc && o.ObservedAfter == newValue))
        {
            return Note("Already applied by a completed operation. Request a new snapshot to see it in the model data.");
        }

        var basis = input.Basis(entity, mapping.AttributeKey);
        return new PlanItem(entity.Tag.Value, mapping.AttributeKey.Value, mapping.ParameterName,
            new OperationProposal(entity.ProjectId, reference.RevitModelId, snapshot.Id, reference.Id, entity.Id, entity.Tag.Value, element.UniqueId, element.ElementId,
                element.Mark, mapping.AttributeKey, mapping.ParameterName, parameter.Value, newValue, basis.InterpretationId, basis.Sources),
            $"'{parameter.Value}' → '{newValue}'.");
    }

    /// <summary>
    /// Before sending: compares an approved operation with the model's latest snapshot. Returns null when it is still
    /// current, otherwise why it is stale. The add-in checks the live model again before executing.
    /// </summary>
    public static string? CheckStillCurrent(ModelOperation operation, ModelReference? reference, ModelSnapshot? latest)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (reference is null || !reference.IsLinked)
        {
            return "The element link was removed after the operation was prepared.";
        }

        if (reference.Status == ModelReferenceStatus.Missing)
        {
            return "The linked element is missing from the latest snapshot.";
        }

        if (latest is null || latest.Id == operation.PlannedFromSnapshotId)
        {
            return null;
        }

        var element = latest.FindElement(operation.ElementUniqueId);
        if (element is null)
        {
            return "The element is not in the latest snapshot.";
        }

        var value = element.FindParameter(operation.ParameterName)?.Value;
        return string.Equals(value ?? string.Empty, operation.ExpectedPreviousValue ?? string.Empty, StringComparison.Ordinal)
            ? null
            : $"A newer snapshot shows '{operation.ParameterName}' = '{value}', not '{operation.ExpectedPreviousValue}'. Prepare the operation again.";
    }
}
