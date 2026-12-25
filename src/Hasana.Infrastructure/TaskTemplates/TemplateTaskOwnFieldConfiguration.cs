using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Has the value of a Dropdown field go with its option.</summary>
internal sealed class TemplateTaskOwnFieldConfiguration : IEntityTypeConfiguration<TemplateTaskOwnField>
{
    public void Configure(EntityTypeBuilder<TemplateTaskOwnField> builder) => builder.HasOne(value => value.Option).WithMany().OnDelete(DeleteBehavior.Cascade);
}
