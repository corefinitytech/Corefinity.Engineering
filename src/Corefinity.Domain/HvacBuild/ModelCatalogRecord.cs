using Corefinity.Domain.Common;

namespace Corefinity.Domain.HvacBuild;

/// <summary>
/// The levels, family types, duct types and duct systems a model had when Revit last reported them (D-030), kept as
/// the contract JSON Revit sent. The HVAC builder offers these names; it never invents a family or type.
/// </summary>
public sealed class ModelCatalogRecord : Entity<ModelCatalogRecordId>
{
    public const int ContentMaxLength = 8 * 1024 * 1024;

    private ModelCatalogRecord(ModelCatalogRecordId id)
        : base(id)
    {
        Content = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    public Guid PackageId { get; private set; }

    public DateTimeOffset CapturedAtUtc { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public string Content { get; private set; }

    public static ModelCatalogRecord Record(ProjectId projectId, RevitModelId modelId, Guid packageId, DateTimeOffset capturedAt, DateTimeOffset receivedAt, string content) =>
        new(ModelCatalogRecordId.New())
        {
            ProjectId = projectId,
            RevitModelId = modelId,
            PackageId = packageId == Guid.Empty ? throw new DomainException("A package id is required.") : packageId,
            CapturedAtUtc = Guard.Utc(capturedAt, "Capture time"),
            ReceivedAtUtc = Guard.Utc(receivedAt, "Receive time"),
            Content = Guard.RequiredText(content, "Catalog", ContentMaxLength),
        };
}
