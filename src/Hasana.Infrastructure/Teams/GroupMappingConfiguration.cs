using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Teams;

/// <summary>Stores <see cref="GroupMapping.Role" /> as its name, and lets one group be mapped to workspace admin once.</summary>
internal sealed class GroupMappingConfiguration : IEntityTypeConfiguration<GroupMapping>
{
    private const int MAX_ROLE_LENGTH = 20;

    public void Configure(EntityTypeBuilder<GroupMapping> builder)
    {
        builder.Property(mapping => mapping.Role).HasConversion<string>().HasMaxLength(MAX_ROLE_LENGTH);
        builder.HasOne(mapping => mapping.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(mapping => new { mapping.Group, mapping.TeamId }).IsUnique().AreNullsDistinct(false);
    }
}
