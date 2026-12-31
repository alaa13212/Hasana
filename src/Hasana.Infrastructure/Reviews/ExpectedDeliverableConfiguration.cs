using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Leaves an Expected deliverable without a kind, or what it was handed over as, when that goes, and keeps a team that is to approve one from being deleted.</summary>
internal sealed class ExpectedDeliverableConfiguration : IEntityTypeConfiguration<ExpectedDeliverable>
{
    public void Configure(EntityTypeBuilder<ExpectedDeliverable> builder)
    {
        builder.HasOne(expected => expected.Kind).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(expected => expected.Attachment).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(expected => expected.Deliverable).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(expected => expected.ApproverTeam).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
