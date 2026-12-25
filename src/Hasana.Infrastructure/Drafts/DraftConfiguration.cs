using Hasana.Domain.Drafts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Stores a draft's links as JSON, keeps the files uploaded for it, and hides the drafts of deleted tasks and of the forms of deleted projects.</summary>
internal sealed class DraftConfiguration : IEntityTypeConfiguration<Draft>
{
    public void Configure(EntityTypeBuilder<Draft> builder)
    {
        builder.OwnsMany(draft => draft.Links, links => links.ToJson());
        builder.HasOne(draft => draft.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(draft => draft.Attachments).WithOne(attachment => attachment.Draft).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Task).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Form).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(draft => (draft.Task != null && draft.Task.DeletedAt == null) || draft.Form != null);
    }
}
