using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Organisations;

/// <summary>Stores <see cref="Organisation.DefaultLanguage" /> as its code.</summary>
internal sealed class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    private const int MAX_LANGUAGE_LENGTH = 10;

    public void Configure(EntityTypeBuilder<Organisation> builder) =>
        builder.Property(organisation => organisation.DefaultLanguage)
            .HasConversion(language => language.Code, code => Language.Find(code) ?? Language.WORKSPACE_DEFAULT)
            .HasMaxLength(MAX_LANGUAGE_LENGTH);
}
