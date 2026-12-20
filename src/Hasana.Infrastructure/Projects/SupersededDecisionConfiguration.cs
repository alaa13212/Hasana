using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Ties a superseded decision to the Recorded decision that supersedes it and to exactly one earlier decision, going with any of them.</summary>
internal sealed class SupersededDecisionConfiguration : IEntityTypeConfiguration<SupersededDecision>
{
    private const string ONE_EARLIER_CONSTRAINT = "ck_superseded_decisions_one_earlier";

    public void Configure(EntityTypeBuilder<SupersededDecision> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(ONE_EARLIER_CONSTRAINT, "(earlier_decision_id IS NULL) <> (request_id IS NULL)"));
        builder.HasOne(link => link.Decision).WithMany(decision => decision.Supersedes);
        builder.HasOne(link => link.EarlierDecision).WithMany(decision => decision.SupersededBy).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(link => link.Request).WithMany(request => request.SupersededBy).OnDelete(DeleteBehavior.Cascade);
    }
}
