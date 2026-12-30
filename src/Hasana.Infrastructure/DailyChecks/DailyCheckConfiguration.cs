using Hasana.Domain.DailyChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Stores the members a Daily check leaves out as JSON.</summary>
internal sealed class DailyCheckConfiguration : IEntityTypeConfiguration<DailyCheck>
{
    public void Configure(EntityTypeBuilder<DailyCheck> builder) => builder.OwnsMany(check => check.LeftOut, members => members.ToJson());
}
