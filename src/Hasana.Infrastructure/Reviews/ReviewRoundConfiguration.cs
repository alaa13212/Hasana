using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Keeps the Author of a round, stores its outcome on GitHub by name and loads it with the reviews given there.</summary>
internal sealed class ReviewRoundConfiguration : IEntityTypeConfiguration<ReviewRound>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<ReviewRound> builder)
    {
        builder.Property(round => round.MirroredOutcome).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Navigation(round => round.GitHubReviews).AutoInclude();
        builder.HasOne(round => round.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
