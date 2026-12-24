using Hasana.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Forms;

/// <summary>Stores <see cref="FormNamePart.Kind" /> as its name, and drops a part with its question.</summary>
internal sealed class FormNamePartConfiguration : IEntityTypeConfiguration<FormNamePart>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<FormNamePart> builder)
    {
        builder.Property(part => part.Kind).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(part => part.Question).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
