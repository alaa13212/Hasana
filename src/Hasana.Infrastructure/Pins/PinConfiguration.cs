using Hasana.Domain.Pins;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Pins;

/// <summary>Keeps each Pin on one project, portfolio, team or named view and drops it with what it is on.</summary>
internal sealed class PinConfiguration : IEntityTypeConfiguration<Pin>
{
    private const string ONE_SUBJECT_CONSTRAINT = "ck_pins_one_subject";

    public void Configure(EntityTypeBuilder<Pin> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(ONE_SUBJECT_CONSTRAINT, "num_nonnulls(project_id, portfolio_id, team_id, saved_view_id) = 1"));
        builder.HasOne(pin => pin.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(pin => pin.Portfolio).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(pin => pin.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(pin => pin.SavedView).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
