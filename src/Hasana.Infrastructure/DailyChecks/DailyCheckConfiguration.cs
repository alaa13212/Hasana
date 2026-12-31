using Hasana.Domain.DailyChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Stores the reasons of a Daily check to mention people as their names, and the members it leaves out as JSON.</summary>
internal sealed class DailyCheckConfiguration : IEntityTypeConfiguration<DailyCheck>
{
    private const int MAX_REASONS_LENGTH = 100;

    public void Configure(EntityTypeBuilder<DailyCheck> builder)
    {
        builder.Property(check => check.Reasons).HasConversion<string>().HasMaxLength(MAX_REASONS_LENGTH);
        builder.OwnsMany(check => check.LeftOut, members => members.ToJson());
    }
}
