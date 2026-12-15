using Corefinity.Domain.Audit;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Actor).HasMaxLength(AuditEvent.ActorMaxLength).IsRequired();
        builder.Property(e => e.EventType).HasMaxLength(AuditEvent.EventTypeMaxLength).IsRequired();
        builder.Property(e => e.SubjectType).HasMaxLength(AuditEvent.SubjectTypeMaxLength).IsRequired();
        builder.Property(e => e.Summary).HasMaxLength(AuditEvent.SummaryMaxLength).IsRequired();
        builder.HasIndex(e => new { e.ProjectId, e.OccurredAtUtc });
        builder.HasIndex(e => new { e.SubjectType, e.SubjectId });
    }
}
