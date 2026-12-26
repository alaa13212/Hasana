using Hasana.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Forms;

/// <summary>Leaves out deleted Forms and those of a deleted project, and has one send to its own team's Intake, or to no section, once the one it names is gone.</summary>
internal sealed class FormConfiguration : IEntityTypeConfiguration<Form>
{
    public void Configure(EntityTypeBuilder<Form> builder)
    {
        builder.HasQueryFilter(form => form.DeletedAt == null && form.Project != null!);
        builder.HasOne(form => form.SavedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(form => form.IntakeTeam).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(form => form.Section).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
