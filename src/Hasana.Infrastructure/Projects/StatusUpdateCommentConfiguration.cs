using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Keeps a Status update comment's author and the person who deleted it when the comment goes.</summary>
internal sealed class StatusUpdateCommentConfiguration : IEntityTypeConfiguration<StatusUpdateComment>
{
    public void Configure(EntityTypeBuilder<StatusUpdateComment> builder)
    {
        builder.HasOne(comment => comment.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(comment => comment.DeletedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
