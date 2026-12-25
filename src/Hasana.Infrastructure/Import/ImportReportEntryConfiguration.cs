using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Import;

/// <summary>Stores a goal's figures in Asana and in Hasana beside the entry that reports them.</summary>
internal sealed class ImportReportEntryConfiguration : IEntityTypeConfiguration<ImportReportEntry>
{
    public void Configure(EntityTypeBuilder<ImportReportEntry> builder)
    {
        builder.ComplexProperty(entry => entry.AsanaFigure, HasStanding);
        builder.ComplexProperty(entry => entry.Figure, HasStanding);
    }

    private static void HasStanding(ComplexPropertyBuilder<GoalStanding> figure) => figure.ComplexProperty(standing => standing.Measure, measure => measure.HasGoalMeasure());
}
