using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores <see cref="Deliverable.Rule" /> as its name, and loads a deliverable with its pull request and kind.</summary>
internal sealed class DeliverableConfiguration : IEntityTypeConfiguration<Deliverable>
{
    internal const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<Deliverable> builder)
    {
        builder.Property(deliverable => deliverable.Rule).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Navigation(deliverable => deliverable.PullRequest).AutoInclude();
        builder.Navigation(deliverable => deliverable.Kind).AutoInclude();
        builder.HasOne(deliverable => deliverable.Kind).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(deliverable => deliverable.Team).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
