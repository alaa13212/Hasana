using Hasana.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Ties an attachment to the comment or round it is on, keeps whoever added it, and hides attachments taken off.</summary>
internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.HasQueryFilter(attachment => attachment.DeletedAt == null);
        builder.HasOne(attachment => attachment.AddedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(attachment => attachment.Comment).WithMany(comment => comment.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.ReviewRound).WithMany(round => round.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.DecisionRound).WithMany(round => round.Attachments).OnDelete(DeleteBehavior.Cascade);
    }
}
