using Hasana.Domain.Organisations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Organisations;

/// <summary>Stores <see cref="OrganisationSettingChange.Setting" /> by name, and keeps a person who changed a setting.</summary>
internal sealed class OrganisationSettingChangeConfiguration : IEntityTypeConfiguration<OrganisationSettingChange>
{
    public void Configure(EntityTypeBuilder<OrganisationSettingChange> builder)
    {
        builder.Property(change => change.Setting).HasConversion<string>();
        builder.HasOne(change => change.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
