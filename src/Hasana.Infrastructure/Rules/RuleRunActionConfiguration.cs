using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action of a run did by name, and forgets a section, person or team that is removed.</summary>
internal sealed class RuleRunActionConfiguration : IEntityTypeConfiguration<RuleRunAction>
{
    public void Configure(EntityTypeBuilder<RuleRunAction> builder)
    {
        builder.Property(action => action.Kind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Status).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.HasOne(action => action.Section).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Person).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Team).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
