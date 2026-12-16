using Hasana.Domain.Drafts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Stores a draft's kind as its name and its links as JSON, keeps the files uploaded for it, and hides the drafts of deleted tasks.</summary>
internal sealed class DraftConfiguration : IEntityTypeConfiguration<Draft>
{
    private const int MAX_KIND_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Draft> builder)
    {
        builder.Property(draft => draft.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.OwnsMany(draft => draft.Links, links => links.ToJson());
        builder.HasOne(draft => draft.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(draft => draft.Attachments).WithOne(attachment => attachment.Draft).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(draft => draft.Task.DeletedAt == null);
    }
}
