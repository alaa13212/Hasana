using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Leaves out what the Rules of a deleted project name, and stores the kind of a thing and why it is missing by name.</summary>
internal sealed class RuleNamingConfiguration : IEntityTypeConfiguration<RuleNaming>
{
    public void Configure(EntityTypeBuilder<RuleNaming> builder)
    {
        builder.HasQueryFilter(naming => naming.Rule.TeamId != null || naming.Rule.PersonId != null || naming.Rule.Project != null);
        builder.Property(naming => naming.Thing).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(naming => naming.Fault).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
    }
}
