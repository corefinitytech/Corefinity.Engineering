using Corefinity.Application.Common.Abstractions;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Observations;

namespace Corefinity.Application.EngineeringData;

/// <summary>Builds <see cref="InterpretationView"/>s with their full provenance: observations, source locations, documents, producers.</summary>
internal sealed class InterpretationViewBuilder(
    IInterpretationRepository interpretations,
    IObservationRepository observations,
    ISourceReferenceRepository sourceReferences,
    IDocumentRepository documents,
    IContractImportRepository imports,
    IConflictRepository conflicts)
{
    public async Task<IReadOnlyList<InterpretationView>> ListAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await interpretations.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        return await BuildAsync(projectId, list, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InterpretationView>> BuildAsync(ProjectId projectId, IReadOnlyCollection<Interpretation> list, CancellationToken cancellationToken)
    {
        var observationList = await observations.GetManyAsync([.. list.SelectMany(i => i.ObservationIds).Distinct()], cancellationToken).ConfigureAwait(false);
        var observationById = observationList.ToDictionary(o => o.Id);
        var sources = (await sourceReferences.GetManyAsync([.. observationList.SelectMany(o => o.SourceReferenceIds).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.Id);
        var revisions = (await documents.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .SelectMany(d => d.Revisions.Select(r => (Revision: r, Document: d)))
            .ToDictionary(x => x.Revision.Id);
        var producers = (await imports.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(i => i.Id, i => i.ProducerName ?? i.FileName);
        var openConflictByInterpretation = (await conflicts.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.Status == ConflictStatus.Open)
            .SelectMany(c => c.InterpretationIds.Select(id => (id, c.Id)))
            .ToDictionary(x => x.id, x => x.Id);

        return
        [
            .. list
                .OrderBy(i => i.NormalizedTag, StringComparer.Ordinal)
                .ThenBy(i => i.AttributeKey.Value, StringComparer.Ordinal)
                .ThenBy(i => i.CreatedAtUtc)
                .Select(i =>
                {
                    var supporting = i.ObservationIds.Select(id => observationById[id]).ToList();
                    var sourceViews = supporting
                        .SelectMany(o => o.SourceReferenceIds)
                        .Distinct()
                        .Select(id => sources[id])
                        .Select(s => new SourceView(s.Id, revisions[s.DocumentRevisionId].Document.Title, revisions[s.DocumentRevisionId].Revision.Number, s.Describe(), s.ExtractedText))
                        .ToList();
                    var producer = string.Join(", ", supporting.Select(o => producers.GetValueOrDefault(o.ContractImportId, "?")).Distinct());
                    var confidence = supporting.Select(o => o.Confidence).Where(c => c is not null).Min();
                    ConflictId? conflict = openConflictByInterpretation.TryGetValue(i.Id, out var conflictId) && ConflictDetector.IsLive(i) ? conflictId : null;
                    return new InterpretationView(i.Id, i.EntityTag.Value, i.NormalizedTag, i.AttributeKey.Value, i.ProposedValue.ToString(), i.Status,
                        producer, i.CreatedAtUtc, i.ReviewedBy, i.ReviewedAtUtc, i.ReviewComment, confidence, sourceViews, conflict);
                }),
        ];
    }
}
