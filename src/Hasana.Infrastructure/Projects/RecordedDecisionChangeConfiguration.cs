using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Stores <see cref="RecordedDecisionChange.Kind" /> as its name, and keeps the person who made a change.</summary>
internal sealed class RecordedDecisionChangeConfiguration : IEntityTypeConfiguration<RecordedDecisionChange>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<RecordedDecisionChange> builder)
    {
        builder.Property(change => change.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.HasOne(change => change.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
