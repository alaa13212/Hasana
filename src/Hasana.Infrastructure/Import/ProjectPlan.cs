using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What Asana planned of a crawled project: a Delivery project takes it, and a Backlog drops it into the Import report.</summary>
internal sealed class ProjectPlan(ProjectFacts facts)
{
    private readonly PlannedDates _dates = PlannedDates.Of(facts.Record);

    private readonly bool _isCompleted = facts.Record["completed"].AsFlag() ?? false;

    private readonly bool _isArchived = facts.Record["archived"].AsFlag() ?? facts.Asana.IsArchived;

    /// <summary>Gives <paramref name="project" />, which knows its kind and creation, its dates, completion, archiving and Status cadence, and tells <paramref name="report" /> what its kind drops.</summary>
    public void ApplyTo(Project project, ImportReport report)
    {
        if (_isArchived || (_isCompleted && project.Kind == ProjectKind.Backlog))
            project.Archive();

        if (project.Kind == ProjectKind.Backlog)
        {
            ReportDropped(report);
            return;
        }

        project.Plan(_dates.Start, _dates.Due);
        project.CountPassedTargetFinishAsTold(facts.Calendar.Today);
        if (_isCompleted)
            project.Complete(null, facts.Record["completed_at"].AsMoment() ?? project.CreatedAt);

        if (facts.StatusUpdates.RecordsOf().Any())
            project.StatusCadence = StatusCadence.EveryTwoWeeks;
    }

    private void ReportDropped(ImportReport report)
    {
        if (_dates.Start is not null)
            report.Add(new ReportedLoss(ImportReportKind.StartDateDropped, Date: _dates.Start));

        if (_dates.Due is not null)
            report.Add(new ReportedLoss(ImportReportKind.TargetFinishDropped, Date: _dates.Due));

        if (_isCompleted)
            report.Add(new ReportedLoss(ImportReportKind.CompletionDropped, Date: DayOf(facts.Record["completed_at"])));

        foreach (JsonObject update in facts.StatusUpdates.RecordsOf())
            report.Add(new ReportedLoss(ImportReportKind.StatusUpdateDropped, update["title"].AsText(), DayOf(update["created_at"])));
    }

    private DateOnly? DayOf(JsonNode? moment) => moment.AsMoment() is { } at ? facts.Calendar.DayOf(at) : null;
}
