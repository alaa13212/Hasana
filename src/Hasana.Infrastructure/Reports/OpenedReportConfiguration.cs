using Hasana.Domain.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reports;

/// <summary>Keeps each opened Report on one team, project or portfolio and drops it with what it is on.</summary>
internal sealed class OpenedReportConfiguration : IEntityTypeConfiguration<OpenedReport>
{
    private const string ONE_SUBJECT_CONSTRAINT = "ck_opened_reports_one_subject";

    public void Configure(EntityTypeBuilder<OpenedReport> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(ONE_SUBJECT_CONSTRAINT, "num_nonnulls(team_id, project_id, portfolio_id) = 1"));
        builder.HasOne(opened => opened.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(opened => opened.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(opened => opened.Portfolio).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
