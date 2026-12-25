using Hasana.Domain.ProjectTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Takes the ids of a template's fields from those of Custom fields, which no two of either kind share.</summary>
internal sealed class ProjectTemplateFieldConfiguration : IEntityTypeConfiguration<ProjectTemplateField>
{
    public void Configure(EntityTypeBuilder<ProjectTemplateField> builder) =>
        builder.Property(field => field.Id).HasDefaultValueSql("nextval('custom_fields_id_seq')");
}
