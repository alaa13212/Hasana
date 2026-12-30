using Hasana.Domain.Rules;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what set a run off by name and the Branches the task took as JSON, deletes the runs with their Rule and purged task, and forgets a Rule that set one off once it is purged.</summary>
internal sealed class RuleRunConfiguration : IEntityTypeConfiguration<RuleRun>
{
    public void Configure(EntityTypeBuilder<RuleRun> builder)
    {
        builder.Property(run => run.Trigger).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(run => run.SetOffByKind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(run => run.Route).IsStoredAsJson();
        builder.HasOne(run => run.Rule).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(run => run.Task).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(run => run.SetOffBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(run => run.SetOffByRule).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
