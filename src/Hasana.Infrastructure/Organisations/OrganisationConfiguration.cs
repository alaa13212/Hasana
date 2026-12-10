using Hasana.Domain.Organisations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Organisations;

/// <summary>Stores <see cref="Organisation.TeamSource" /> as its name.</summary>
internal sealed class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    private const int MAX_TEAM_SOURCE_LENGTH = 30;

    public void Configure(EntityTypeBuilder<Organisation> builder) =>
        builder.Property(organisation => organisation.TeamSource).HasConversion<string>().HasMaxLength(MAX_TEAM_SOURCE_LENGTH);
}
