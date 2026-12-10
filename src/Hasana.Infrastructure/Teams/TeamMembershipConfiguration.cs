using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Teams;

/// <summary>Stores <see cref="TeamMembership.Role" /> as its name.</summary>
internal sealed class TeamMembershipConfiguration : IEntityTypeConfiguration<TeamMembership>
{
    private const int MAX_ROLE_LENGTH = 20;

    public void Configure(EntityTypeBuilder<TeamMembership> builder) =>
        builder.Property(membership => membership.Role).HasConversion<string>().HasMaxLength(MAX_ROLE_LENGTH);
}
