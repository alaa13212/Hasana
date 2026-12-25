using Hasana.Domain.Drafts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Stores a draft's links as JSON, keeps the files uploaded for it, and hides the drafts of deleted tasks.</summary>
internal sealed class DraftConfiguration : IEntityTypeConfiguration<Draft>
{
    public void Configure(EntityTypeBuilder<Draft> builder)
    {
        builder.OwnsMany(draft => draft.Links, links => links.ToJson());
        builder.HasOne(draft => draft.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(draft => draft.Attachments).WithOne(attachment => attachment.Draft).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(draft => draft.Task.DeletedAt == null);
    }
}
