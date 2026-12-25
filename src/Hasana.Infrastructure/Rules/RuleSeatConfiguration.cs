using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Leaves out the seats of the Rules of a deleted project.</summary>
internal sealed class RuleSeatConfiguration : IEntityTypeConfiguration<RuleSeat>
{
    public void Configure(EntityTypeBuilder<RuleSeat> builder)
    {
        builder.HasQueryFilter(seat => seat.Rule.TeamId != null || seat.Rule.Project != null);
        builder.HasOne(seat => seat.Team).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
