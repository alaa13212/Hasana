using Hasana.Domain;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportStatusUpdates(HasanaDbContext db, IImportedWork imported, IImportPeople people, IMarkdownText markdown) : IImportStatusUpdates
{
    /// <summary>The Hasana value of each status Asana gives a project's update.</summary>
    private static readonly Dictionary<string, StatusUpdateValue> PROJECT_VALUES = new()
    {
        ["on_track"] = StatusUpdateValue.OnTrack,
        ["at_risk"] = StatusUpdateValue.AtRisk,
        ["off_track"] = StatusUpdateValue.OffTrack,
        ["on_hold"] = StatusUpdateValue.OnHold,
        ["complete"] = StatusUpdateValue.Complete,
        ["dropped"] = StatusUpdateValue.Dropped,
    };

    public async Task AddAsync(ProjectFacts facts, ProjectStructure structure, CancellationToken cancellationToken)
    {
        if (structure.Project.Kind == ProjectKind.Backlog)
            return;

        IReadOnlyList<PostedStatusUpdate> posted = PostedStatusUpdate.ListOf(facts.StatusUpdates.RecordsOf(), structure.Project.CreatedAt);
        if (posted.Count == 0)
            return;

        ImportReport report = new(structure.Source);
        StatusUpdateBuilder<StatusUpdate, StatusUpdateValue> builder = new(report, facts.Calendar, markdown) { Values = PROJECT_VALUES, People = await EnsurePeopleAsync(posted, cancellationToken) };
        List<IWorkRecord> rows = new();
        foreach (PostedStatusUpdate each in posted)
        {
            if (builder.Build(each) is not { } update)
                continue;

            update.ProjectId = structure.Project.Id;
            rows.Add(update);
            rows.AddRange(builder.LikersOf(each).Select(personId => new StatusUpdateLike { StatusUpdate = update, PersonId = personId }));
        }

        await imported.AddAsync(new ImportAddition(structure.Source.LoadId, rows) { Report = report.Entries }, cancellationToken);
    }

    public async Task<StatusUpdatePeople> EnsurePeopleAsync(IReadOnlyList<PostedStatusUpdate> posted, CancellationToken cancellationToken) => new(
        await people.EnsureListedAsync(posted.Select(update => update.Author).OfType<AsanaPerson>().Concat(posted.SelectMany(update => update.Writing.Mentioned)).ToList(), cancellationToken),
        await people.EnsureAsync(posted.SelectMany(update => update.Likers).ToList(), cancellationToken));

    public GoalStatusUpdate? AddTo(ImportedGoal arrival, PostedGoalUpdates updates)
    {
        (GoalFacts facts, Goal goal, AsanaGoalMeasure measure, ImportReport report) = arrival;
        StatusUpdateBuilder<GoalStatusUpdate, GoalStatus> builder = new(report, updates.Calendar, markdown) { Values = GoalFacts.STATUSES, People = updates.People };
        List<GoalStatusUpdate> added = new();
        foreach (PostedStatusUpdate each in updates.Posted)
        {
            if (builder.Build(each) is not { } update)
                continue;

            added.Add(update);
            db.GoalStatusUpdateLikes.AddRange(builder.LikersOf(each).Select(personId => new GoalStatusUpdateLike { StatusUpdate = update, PersonId = personId }));
        }

        GoalStatusUpdate? closing = null;
        if (facts.Result is { } result)
        {
            closing = added.LastOrDefault(update => update.Value == result);
            if (closing is null)
            {
                added.Add(closing = new GoalStatusUpdate { Value = result, PostedAt = goal.CreatedAt });
                report.Add(new ReportedLoss(ImportReportKind.GoalClosingDayMissing));
            }

            closing.Progress = measure.Standing;
        }

        goal.StatusUpdates.AddRange(added);
        return closing;
    }

    public async Task ReportLeftOutAsync(long loadId, CancellationToken cancellationToken)
    {
        ImportReport report = new(ImportSource.OfWhole(loadId));
        if (await db.StatusUpdates.IgnoreQueryFilters().AnyAsync(update => update.IsImported && update.Project.ImportLoadId == loadId, cancellationToken))
            report.Add(new ReportedLoss(ImportReportKind.StatusUpdateCommentsLeftOut));

        if (await db.Goals.IgnoreQueryFilters().AnyAsync(goal => goal.ImportLoadId == loadId, cancellationToken))
            report.Add(new ReportedLoss(ImportReportKind.GoalCommentsLeftOut));

        if (await db.TaskTemplates.IgnoreQueryFilters().AnyAsync(template => template.ImportLoadId == loadId, cancellationToken))
            report.Add(new ReportedLoss(ImportReportKind.TaskTemplateDetailsLeftOut));

        if (await db.ImportLoadProjects.AnyAsync(project => project.LoadId == loadId && project.Project.Items.All(item => item.Kind != RawItemKind.TaskTemplates), cancellationToken))
            report.Add(new ReportedLoss(ImportReportKind.TemplatesNotCrawled));

        report.Add(new ReportedLoss(ImportReportKind.FormsAndRulesLeftOut));
        db.ImportReportEntries.AddRange(report.Entries);
    }
}
