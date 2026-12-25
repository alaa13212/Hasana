using System.Text.Json.Nodes;
using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class GoalLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IImportShares shares, IRawCrawl crawl, IWorkingCalendarService calendars, IMarkdownText markdown, TimeProvider clock) : IGoalLoader
{
    public async Task LoadAsync(GoalLoad load, CancellationToken cancellationToken)
    {
        ImportLoadGoal planned = await db.ImportLoadGoals.AsNoTracking().Include(row => row.Goal).SingleAsync(row => row.LoadId == load.LoadId && row.GoalId == load.AsanaGoalId, cancellationToken);
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, planned.Goal.Gid), cancellationToken);
        GoalFacts facts = await ReadFactsAsync(planned.Goal.Gid, cancellationToken);
        if (facts.Visibility == ItemVisibility.Private)
            await people.EnsureAsync(facts.Shares.Where(share => !share.IsTeam).Concat(facts.Owner is { } owner ? [owner] : []).Select(share => share.Member).ToList(), cancellationToken);

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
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
            goal.Describe(StoredText.Of(facts.Description, markdown, cancellationToken));
            if (isPeriodGiven)
                report.Add(new ReportedLoss(ImportReportKind.GoalPeriodGiven));

            Arrival arrival = new(facts, goal, report);
            Measure(arrival);
            await ShareAsync(arrival, cancellationToken);
            db.Goals.Add(goal);
            db.ImportReportEntries.AddRange(report.Entries);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        });
    }

    private async Task<GoalFacts> ReadFactsAsync(string gid, CancellationToken cancellationToken)
    {
        StoredRawItems items = crawl.SharedItems;
        JsonObject record = (await crawl.ReadDefinitionsAsync(RawItemKind.Goals, cancellationToken)).GetValueOrDefault(gid) ?? throw new InvalidOperationException($"The crawl holds no record of the goal {gid}.");
        IEnumerable<AsanaShare?> sharing = await items.ReadLatestAsync(RawItemKind.GoalMembers, gid, cancellationToken) is { } memberships
            ? memberships.RecordsOf().Select(AsanaShare.Of)
            : record["followers"].RecordsOf().Select(AsanaShare.OfListed);
        string? ownerGid = record["owner"].GidOf();
        JsonNode? updates = await items.ReadAsync(RawItemKind.GoalStatusUpdates, gid, cancellationToken);
        return new GoalFacts(record, sharing.OfType<AsanaShare>().Where(share => share.Member.Gid != ownerGid).DistinctBy(share => share.Member.Gid).ToList(), updates.RecordsOf().ToList());
    }

    /// <summary>Measures the goal as Asana did, at the number it was at there, and reports what of that is lost.</summary>
    private void Measure(Arrival arrival)
    {
        (GoalFacts facts, Goal goal, ImportReport report) = arrival;
        AsanaGoalMeasure brought = AsanaGoalMeasure.Of(facts.Record["metric"]);
        DateTimeOffset now = clock.GetUtcNow();
        goal.MeasureBy(brought.Measure, now);
        if (brought.Value is { } number)
            db.GoalValues.Add(new GoalValue { Goal = goal, Line = goal.Line, Kind = goal.Measure.Kind, Unit = goal.Measure.Unit, Number = number, At = now });

        if (brought.Loss is { } loss)
            report.Add(loss);
    }

    /// <summary>Makes the Asana owner the Goal owner when they may be, else reports that the goal has none, and adds its Goal members, holding all of them and the teams.</summary>
    private async Task ShareAsync(Arrival arrival, CancellationToken cancellationToken)
    {
        (GoalFacts facts, Goal goal, ImportReport report) = arrival;
        List<HeldShare> held = (await shares.HoldAsync(facts.Owner is { } owner ? [owner, .. facts.Shares] : facts.Shares, cancellationToken)).ToList();
        await db.HoldTeamTreeAsync(cancellationToken);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (facts.Owner is not null)
        {
            HeldShare named = held[0];
            if (named.PersonId is { } ownerId && await db.People.AnyAsync(person => person.Id == ownerId && person.DeactivatedAt == null, cancellationToken) && (await RightsOfAsync(ownerId)).CanOwn(goal.TeamId))
                goal.OwnerId = ownerId;
            else
            {
                report.Add(new ReportedLoss(ImportReportKind.GoalOwnerDropped, named.Share.Member.Name));
                held[0] = named with { Share = named.Share with { CanEdit = false } };
            }
        }

        ShareTarget target = new()
        {
            Visibility = goal.Visibility,
            TeamId = goal.TeamId,
            AsanaTeamGid = facts.Record["team"].GidOf(),
            CanChangeAsync = async personId => (await RightsOfAsync(personId)).CanChange(goal.TeamId),
            EditingLost = ImportReportKind.GoalEditingLost,
            TeamDropped = ImportReportKind.GoalTeamDropped,
            Report = report,
        };
        goal.Members.AddRange((await shares.SettleAsync(held, target, cancellationToken)).Select(personId => new GoalMember { PersonId = personId }));

        async Task<GoalRights> RightsOfAsync(long personId) => new(tree, await db.ReadStandingAsync(personId, cancellationToken));
    }

    /// <summary>A goal being made, from what, and the report of what it loses.</summary>
    private readonly record struct Arrival(GoalFacts Facts, Goal Goal, ImportReport Report);
}
