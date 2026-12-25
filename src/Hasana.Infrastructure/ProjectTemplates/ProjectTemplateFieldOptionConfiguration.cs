using Hasana.Domain.ProjectTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Takes the ids of the options of a template's fields from those of Custom field options, like <see cref="ProjectTemplateFieldConfiguration" /> for the fields.</summary>
internal sealed class ProjectTemplateFieldOptionConfiguration : IEntityTypeConfiguration<ProjectTemplateFieldOption>
{
    public void Configure(EntityTypeBuilder<ProjectTemplateFieldOption> builder) =>
        builder.Property(option => option.Id).HasDefaultValueSql("nextval('custom_field_options_id_seq')");
}
