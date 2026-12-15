using Corefinity.Domain.Common;
using Corefinity.Domain.Projects;

namespace Corefinity.Application.Projects;

public sealed record ProjectSummary(
    ProjectId Id,
    string Code,
    string Name,
    string? Description,
    string? ClientName,
    ProjectStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static ProjectSummary From(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new(project.Id, project.Code.Value, project.Name, project.Description, project.ClientName, project.Status,
            project.CreatedAtUtc, project.UpdatedAtUtc);
    }
}

public sealed record CreateProjectRequest(string Code, string Name, string? Description, string? ClientName);

public sealed record UpdateProjectRequest(ProjectId ProjectId, string Name, string? Description, string? ClientName);

public sealed record AuditEntry(DateTimeOffset OccurredAtUtc, string Actor, string EventType, string Summary);
