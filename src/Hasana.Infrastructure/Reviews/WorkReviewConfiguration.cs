using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores <see cref="WorkReview.Rule" /> as its name, and keeps the Author.</summary>
internal sealed class WorkReviewConfiguration : IEntityTypeConfiguration<WorkReview>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<WorkReview> builder)
    {
        builder.Property(review => review.Rule).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(review => review.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
