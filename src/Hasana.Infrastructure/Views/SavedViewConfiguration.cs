using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Views;

/// <summary>Stores a saved view's enums as names, keeps one default for each page, and deletes the views with their project, team or owner.</summary>
internal sealed class SavedViewConfiguration : IEntityTypeConfiguration<SavedView>
{
    private const int MAX_ENUM_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<SavedView> builder)
    {
        builder.Property(view => view.Page).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(view => view.Layout).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(view => view.CalendarSpan).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(view => view.CompletionFilter).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(view => view.Sort).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(view => view.GroupBy).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH).HasDefaultValue(TaskGroupBy.None);
        builder.Property(view => view.Queue).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasIndex(view => new { view.Page, view.ProjectId, view.ProjectTemplateId, view.TeamId, view.OwnerId }).IsUnique().HasFilter("is_default").AreNullsDistinct(false);
        builder.HasOne(view => view.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(view => view.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(view => view.Owner).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
