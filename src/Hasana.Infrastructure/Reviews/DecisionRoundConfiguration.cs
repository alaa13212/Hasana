using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores <see cref="DecisionRound.Outcome" /> as its name, and keeps the Author and the decider of a round.</summary>
internal sealed class DecisionRoundConfiguration : IEntityTypeConfiguration<DecisionRound>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<DecisionRound> builder)
    {
        builder.Property(round => round.Outcome).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(round => round.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(round => round.Decider).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(round => round.Team).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
