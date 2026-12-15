using Corefinity.Domain.Common;

namespace Corefinity.Domain.Projects;

/// <summary>
/// An engineering project: the boundary that owns documents, engineering data and operations.
/// </summary>
/// <remarks>
/// Fields are limited to those with a current purpose (master specification §8): identification, a description
/// and the client for whom the work is done. Discipline and location are not modelled until a workflow uses them.
/// </remarks>
public sealed class Project : Entity<ProjectId>
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int ClientNameMaxLength = 200;

    private Project(ProjectId id, ProjectCode code, string name, DateTimeOffset createdAtUtc)
        : base(id)
    {
        Code = code;
        Name = name;
        Status = ProjectStatus.Active;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public ProjectCode Code { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public string? ClientName { get; private set; }

    public ProjectStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsArchived => Status == ProjectStatus.Archived;

    public static Project Create(ProjectCode code, string name, string? description, string? clientName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(code);
        var project = new Project(
            ProjectId.New(),
            code,
            Guard.RequiredText(name, "Project name", NameMaxLength),
            Guard.Utc(nowUtc, "Creation time"))
        {
            Description = Guard.OptionalText(description, "Project description", DescriptionMaxLength),
            ClientName = Guard.OptionalText(clientName, "Client name", ClientNameMaxLength),
        };
        return project;
    }

    public void UpdateDetails(string name, string? description, string? clientName, DateTimeOffset nowUtc)
    {
        EnsureActive();
        Name = Guard.RequiredText(name, "Project name", NameMaxLength);
        Description = Guard.OptionalText(description, "Project description", DescriptionMaxLength);
        ClientName = Guard.OptionalText(clientName, "Client name", ClientNameMaxLength);
        Touch(nowUtc);
    }

    public void Archive(DateTimeOffset nowUtc)
    {
        EnsureActive();
        Status = ProjectStatus.Archived;
        Touch(nowUtc);
    }

    public void Reactivate(DateTimeOffset nowUtc)
    {
        if (!IsArchived)
        {
            throw new DomainException($"Project {Code} is already active.");
        }

        Status = ProjectStatus.Active;
        Touch(nowUtc);
    }

    /// <summary>Throws when the project is archived. Called by use cases before changing project content.</summary>
    public void EnsureActive()
    {
        if (IsArchived)
        {
            throw new DomainException($"Project {Code} is archived and cannot be changed.");
        }
    }

    private void Touch(DateTimeOffset nowUtc)
    {
        var now = Guard.Utc(nowUtc, "Update time");
        if (now < UpdatedAtUtc)
        {
            throw new DomainException("Update time must not be earlier than the previous update.");
        }

        UpdatedAtUtc = now;
    }
}
