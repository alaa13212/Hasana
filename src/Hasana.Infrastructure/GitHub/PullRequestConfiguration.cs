using Hasana.Domain.GitHub;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.GitHub;

/// <summary>Stores <see cref="PullRequest.State" /> and <see cref="PullRequest.Decision" /> as their names, and the standing reviews within the pull request.</summary>
internal sealed class PullRequestConfiguration : IEntityTypeConfiguration<PullRequest>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<PullRequest> builder)
    {
        builder.Property(pull => pull.State).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Property(pull => pull.Decision).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.OwnsMany(pull => pull.StandingReviews, reviews => reviews.ToJson());
    }
}
