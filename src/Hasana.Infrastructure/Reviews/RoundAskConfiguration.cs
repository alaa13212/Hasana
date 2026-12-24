using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores <see cref="RoundAsk.Ending" /> as its name, keeps an ask past its round, and keeps whoever was asked.</summary>
internal sealed class RoundAskConfiguration : IEntityTypeConfiguration<RoundAsk>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<RoundAsk> builder)
    {
        builder.Property(ask => ask.Ending).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(ask => ask.ReviewRound).WithMany(round => round.Asks).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(ask => ask.DecisionRound).WithMany(round => round.Asks).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(ask => ask.Person).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(ask => ask.Team).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
