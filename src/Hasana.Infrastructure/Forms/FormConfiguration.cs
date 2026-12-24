using Hasana.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Forms;

/// <summary>Leaves out the Forms of a deleted project.</summary>
internal sealed class FormConfiguration : IEntityTypeConfiguration<Form>
{
    public void Configure(EntityTypeBuilder<Form> builder) => builder.HasQueryFilter(form => form.Project != null!);
}
