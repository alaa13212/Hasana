using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Keeps the person who withdrew a Recorded decision.</summary>
internal sealed class RecordedDecisionConfiguration : IEntityTypeConfiguration<RecordedDecision>
{
    public void Configure(EntityTypeBuilder<RecordedDecision> builder)
    {
        builder.HasOne(decision => decision.WithdrawnBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
