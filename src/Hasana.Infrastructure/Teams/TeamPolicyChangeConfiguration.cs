using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Teams;

/// <summary>Stores <see cref="TeamPolicyChange.Policy" /> by name, and keeps a person who changed a policy.</summary>
internal sealed class TeamPolicyChangeConfiguration : IEntityTypeConfiguration<TeamPolicyChange>
{
    public void Configure(EntityTypeBuilder<TeamPolicyChange> builder)
    {
        builder.Property(change => change.Policy).HasConversion<string>();
        builder.HasOne(change => change.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
