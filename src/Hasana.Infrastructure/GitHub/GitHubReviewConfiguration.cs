using Hasana.Domain.GitHub;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.GitHub;

/// <summary>Stores <see cref="GitHubReview.Kind" /> as its name.</summary>
internal sealed class GitHubReviewConfiguration : IEntityTypeConfiguration<GitHubReview>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<GitHubReview> builder)
    {
        builder.Property(review => review.Kind).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(review => review.Round).WithMany(round => round.GitHubReviews);
    }
}
