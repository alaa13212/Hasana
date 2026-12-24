using Hasana.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Forms;

/// <summary>Lets go of a Tag, a section or an option of a Custom field that is gone.</summary>
internal sealed class FormOptionConfiguration : IEntityTypeConfiguration<FormOption>
{
    public void Configure(EntityTypeBuilder<FormOption> builder)
    {
        builder.HasOne(option => option.FieldOption).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(option => option.Section).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(option => option.Tag).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
