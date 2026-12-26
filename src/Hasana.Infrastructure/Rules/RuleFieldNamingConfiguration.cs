using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Leaves out what the Rules of a deleted project ask for.</summary>
internal sealed class RuleFieldNamingConfiguration : IEntityTypeConfiguration<RuleFieldNaming>
{
    public void Configure(EntityTypeBuilder<RuleFieldNaming> builder) =>
        builder.HasQueryFilter(naming => naming.Rule.TeamId != null || naming.Rule.PersonId != null || naming.Rule.Project != null);
}
