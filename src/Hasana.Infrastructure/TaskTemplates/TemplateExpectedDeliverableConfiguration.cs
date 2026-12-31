using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Leaves an Expected deliverable of a template without its kind or Template role when that goes, and keeps a team that is to approve one from being deleted.</summary>
internal sealed class TemplateExpectedDeliverableConfiguration : IEntityTypeConfiguration<TemplateExpectedDeliverable>
{
    public void Configure(EntityTypeBuilder<TemplateExpectedDeliverable> builder)
    {
        builder.HasOne(expected => expected.Kind).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(expected => expected.ApproverTeam).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(expected => expected.ApproverRole).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
