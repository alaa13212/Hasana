using System.Text.Json.Nodes;
using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class GoalLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IImportShares shares, IImportStatusUpdates statusUpdates, IImportGoalItems items, IRawCrawl crawl, IWorkingCalendarService calendars, IMarkdownText markdown, TimeProvider clock) : IGoalLoader
{
    public async Task LoadAsync(GoalLoad load, CancellationToken cancellationToken)
    {
        ImportLoadGoal planned = await db.ImportLoadGoals.AsNoTracking().Include(row => row.Goal).SingleAsync(row => row.LoadId == load.LoadId && row.GoalId == load.AsanaGoalId, cancellationToken);
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, planned.Goal.Gid), cancellationToken);
        GoalFacts facts = await ReadFactsAsync(planned.Goal.Gid, cancellationToken);
        if (facts.Visibility == ItemVisibility.Private)
            await people.EnsureAsync(facts.Shares.People, cancellationToken);

        facts = facts with { Mentioned = await people.EnsureListedAsync(facts.Notes.Mentioned.ToList(), cancellationToken) };
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IReadOnlyList<PostedStatusUpdate> posted = PostedStatusUpdate.ListOf(facts.StatusUpdates, clock.GetUtcNow());
        PostedGoalUpdates updates = new(posted, await statusUpdates.EnsurePeopleAsync(posted, cancellationToken), calendar);
        DateOnly undatedDay = facts.NewestUpdateAt is { } postedAt ? calendar.DayOf(postedAt) : calendar.Today;
        (GoalPeriod period, bool isPeriodGiven) = facts.PeriodOf(undatedDay, await db.ReadGoalYearStartMonthAsync(cancellationToken));
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            if (!await db.ImportLoads.Running().AnyAsync(row => row.Id == load.LoadId, cancellationToken))
                throw new ImportEndedException();

            ImportReport report = new(new ImportSource(load.LoadId, facts.Gid, facts.Name));
            Goal goal = new()
            {
                Name = facts.Name,
                TeamId = planned.TeamId,
                Visibility = facts.Visibility,
                Period = period,
                CreatedAt = clock.GetUtcNow(),
                ImportLoadId = load.LoadId,
                AsanaGid = facts.Gid,
            };
            goal.ReportEvery(facts.Result is null && facts.StatusUpdates.Count > 0 ? StatusCadence.Monthly : StatusCadence.Off, goal.CreatedAt);
            goal.Describe(StoredText.Of(facts.DescriptionIn(calendar), markdown, cancellationToken));
            if (isPeriodGiven)
                report.Add(new ReportedLoss(ImportReportKind.GoalPeriodGiven));

            if (goal.TeamId is null && facts.IsTeamlessInAsana)
                report.Add(new ReportedLoss(ImportReportKind.GoalTeamMissing));

            ImportedGoal arrival = new(facts, goal, AsanaGoalMeasure.Of(facts.Record["metric"]), report);
            Measure(arrival);
            await ShareAsync(arrival, cancellationToken);
            db.Goals.Add(goal);
            GoalStatusUpdate? closing = statusUpdates.AddTo(arrival, updates);
            await db.SaveChangesAsync(cancellationToken);
            if (closing is not null)
                goal.Close(closing);

            await items.ConnectAsync(arrival, cancellationToken);
            db.ImportReportEntries.AddRange(report.Entries);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        });
    }

    private async Task<GoalFacts> ReadFactsAsync(string gid, CancellationToken cancellationToken)
    {
        StoredRawItems stored = crawl.SharedItems;
        JsonObject record = await crawl.FindDefinitionAsync(RawItemKind.Goals, gid, cancellationToken) ?? throw new InvalidOperationException($"The crawl holds no record of the goal {gid}.");
        AsanaShares sharing = AsanaShares.Of(record, await stored.ReadLatestAsync(RawItemKind.GoalMembers, gid, cancellationToken));
        JsonNode? connected = await stored.ReadAsync(RawItemKind.GoalConnections, gid, cancellationToken);
        return new GoalFacts(record, sharing, (await stored.ReadAsync(RawItemKind.GoalStatusUpdates, gid, cancellationToken)).RecordsOf().ToList())
        {
            Items = connected is null ? null : AsanaGoalItems.Of(connected),
        };
    }

    /// <summary>Measures the goal as Asana did, at the number it was at there, and reports what of that is lost.</summary>
    private void Measure(ImportedGoal arrival)
    {
        (_, Goal goal, AsanaGoalMeasure brought, ImportReport report) = arrival;
        goal.MeasureBy(brought.Measure, goal.CreatedAt);
        if (goal.Measure.Kind.IsByHand() && brought.Value is { } number)
            db.GoalValues.Add(new GoalValue { Goal = goal, Line = goal.Line, Kind = goal.Measure.Kind, Unit = goal.Measure.Unit, Number = number, At = goal.CreatedAt });

        if (brought.Loss is { } loss)
            report.Add(loss);
    }

    /// <summary>Makes the Asana owner the Goal owner when they may be, else reports that the goal has none, and adds its Goal members, holding all of them and the teams.</summary>
    private async Task ShareAsync(ImportedGoal arrival, CancellationToken cancellationToken)
    {
        (GoalFacts facts, Goal goal, _, ImportReport report) = arrival;
        HeldShares held = await shares.HoldAsync(facts.Shares, cancellationToken);
        await db.HoldTeamTreeAsync(cancellationToken);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (held.Owner is { } owner)
        {
            if (owner.PersonId is { } ownerId && await db.People.AnyAsync(person => person.Id == ownerId && person.DeactivatedAt == null, cancellationToken) && (await RightsOfAsync(ownerId)).CanOwn(goal.TeamId))
                goal.OwnerId = ownerId;
            else
            {
                report.Add(new ReportedLoss(ImportReportKind.GoalOwnerDropped, owner.Share.Member.Name));
                held = held with { Owner = owner with { Share = owner.Share with { CanEdit = false } } };
            }
        }

        ShareTarget target = new()
        {
            Visibility = goal.Visibility,
            TeamId = goal.TeamId,
            CanChangeAsync = async personId => (await RightsOfAsync(personId)).CanChange(goal.TeamId),
            EditingLost = ImportReportKind.GoalEditingLost,
            TeamDropped = ImportReportKind.GoalSharedTeamDropped,
            Report = report,
        };
        goal.Members.AddRange((await shares.SettleAsync(held, target, cancellationToken)).Select(personId => new GoalMember { PersonId = personId }));

        async Task<GoalRights> RightsOfAsync(long personId) => new(tree, await db.ReadStandingAsync(personId, cancellationToken));
    }
}
