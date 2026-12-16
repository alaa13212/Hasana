using Hasana.Domain.GitHub;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.GitHub;

/// <summary>Stores <see cref="PullRequest.State" /> as its name, one pull request per deliverable.</summary>
internal sealed class PullRequestConfiguration : IEntityTypeConfiguration<PullRequest>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<PullRequest> builder)
    {
        builder.Property(pull => pull.State).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(pull => pull.Deliverable).WithOne(deliverable => deliverable.PullRequest).HasForeignKey<PullRequest>(pull => pull.DeliverableId);
    }
}
