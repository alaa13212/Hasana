using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Comments;

/// <summary>Keeps a comment's author and the person who deleted it when the comment goes, and indexes deleted comments by when they were deleted.</summary>
internal sealed class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        builder.HasOne(comment => comment.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(comment => comment.DeletedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.IndexDeleted();
    }
}
