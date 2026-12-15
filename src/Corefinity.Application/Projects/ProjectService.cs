using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Projects;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.Projects;

/// <summary>Creates, lists and maintains projects.</summary>
public interface IProjectService
{
    Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancellationToken);

    Task<ProjectSummary> GetAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<ProjectSummary> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken);

    Task<ProjectSummary> UpdateAsync(UpdateProjectRequest request, CancellationToken cancellationToken);

    Task<ProjectSummary> ArchiveAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<ProjectSummary> ReactivateAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntry>> GetHistoryAsync(ProjectId projectId, int maxCount, CancellationToken cancellationToken);
}

internal sealed partial class ProjectService(
    IProjectRepository projects,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<ProjectService> logger) : IProjectService
{
    public async Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var list = await projects.ListAsync(cancellationToken).ConfigureAwait(false);
        return [.. list.OrderBy(p => p.Status).ThenByDescending(p => p.UpdatedAtUtc).Select(ProjectSummary.From)];
    }

    public async Task<ProjectSummary> GetAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        ProjectSummary.From(await RequireAsync(projectId, cancellationToken).ConfigureAwait(false));

    public async Task<ProjectSummary> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var code = ProjectCode.Create(request.Code);
        if (await projects.CodeExistsAsync(code, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainException($"A project with code {code} already exists.");
        }

        var now = clock.GetUtcNow();
        var project = Project.Create(code, request.Name, request.Description, request.ClientName, now);
        projects.Add(project);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "project.created", "project", project.Id.Value,
            $"Created project {project.Code} '{project.Name}'."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        LogProjectCreated(logger, project.Code.Value, project.Id.Value);
        return ProjectSummary.From(project);
    }

    public async Task<ProjectSummary> UpdateAsync(UpdateProjectRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var project = await RequireAsync(request.ProjectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        project.UpdateDetails(request.Name, request.Description, request.ClientName, now);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "project.updated", "project", project.Id.Value,
            $"Updated details of project {project.Code}: name '{project.Name}', client '{project.ClientName ?? "-"}'."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProjectSummary.From(project);
    }

    public async Task<ProjectSummary> ArchiveAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await RequireAsync(projectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        project.Archive(now);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "project.archived", "project", project.Id.Value, $"Archived project {project.Code}."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProjectSummary.From(project);
    }

    public async Task<ProjectSummary> ReactivateAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await RequireAsync(projectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        project.Reactivate(now);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "project.reactivated", "project", project.Id.Value, $"Reactivated project {project.Code}."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProjectSummary.From(project);
    }

    public async Task<IReadOnlyList<AuditEntry>> GetHistoryAsync(ProjectId projectId, int maxCount, CancellationToken cancellationToken)
    {
        var events = await auditLog.ListAsync(projectId, maxCount, cancellationToken).ConfigureAwait(false);
        return [.. events.Select(e => new AuditEntry(e.OccurredAtUtc, e.Actor, e.EventType, e.Summary))];
    }

    private async Task<Project> RequireAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
        ?? throw NotFoundException.For("Project", projectId);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Created project {Code} ({ProjectId})")]
    private static partial void LogProjectCreated(ILogger logger, string code, Guid projectId);
}
