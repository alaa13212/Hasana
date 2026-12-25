using Hasana.Application.Reports;
using Hasana.Application.Visibility;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportGrouper(HasanaDbContext db, IVisibility visibility) : IReportGrouper
{
    private static readonly IReadOnlySet<long> NO_IDS = new HashSet<long>();

    public async Task<IReadOnlyList<ReportGroupBy>> OfferAsync(GroupedWork work, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = await ReadableAsync(work.Work, cancellationToken);
        IQueryable<TaskListing> listings = db.TaskListings();
        IQueryable<long> taskIds = work.TaskIds;
        List<string> names = await db.CustomFields
            .Where(field => field.Kind == CustomFieldKind.Dropdown && !field.IsOffList && readable.Contains(field.ProjectId)
                            && listings.Any(listing => taskIds.Contains(listing.TaskId) && listing.ProjectId == field.ProjectId))
            .Select(field => field.Name).Distinct().ToListAsync(cancellationToken);
        return work.Work.Groupings.Select(grouping => new ReportGroupBy(grouping))
            .Concat(names.GroupBy(name => name.ToLowerInvariant()).Select(same => same.Min(StringComparer.Ordinal)!).Order(StringComparer.InvariantCultureIgnoreCase)
                .Select(name => new ReportGroupBy(ReportGrouping.Field, name)))
            .ToList();
    }

    public async Task<IReadOnlyList<ReportGroup>> GroupAsync(GroupedWork work, ReportGroupBy by, CancellationToken cancellationToken) => by.Grouping switch
    {
        ReportGrouping.Team => await GroupByTeamAsync(work, cancellationToken),
        ReportGrouping.ReviewType => await GroupByReviewAsync(work, cancellationToken),
        _ => await GroupByTaskAsync(work, by, cancellationToken),
    };

    /// <summary>The groups of <paramref name="tasks" /> and <paramref name="reviews" />, each item in every row its places tell.</summary>
    private static List<ReportGroup> Group(Placed<CycleTime> tasks, Placed<CountedAsk> reviews)
    {
        ILookup<ReportRowKey, CycleTime> tasksIn = tasks.ByRow();
        ILookup<ReportRowKey, CountedAsk> reviewsIn = reviews.ByRow();
        return tasksIn.Select(row => row.Key).Union(reviewsIn.Select(row => row.Key)).Select(folded =>
        {
            (ReportRowKey key, string? name) = tasks.Places.Shown(folded);
            if (name is null)
                (key, name) = reviews.Places.Shown(folded);

            return new ReportGroup(key, name, tasksIn[folded].ToList(), reviewsIn[folded].ToList());
        }).ToList();
    }

    /// <summary>The ids of the projects the caller may read that <paramref name="work" /> is grouped by.</summary>
    private async Task<IQueryable<long>> ReadableAsync(ReportedWork work, CancellationToken cancellationToken) =>
        work.ProjectIds ?? db.Projects.Where((await visibility.GetScopeAsync(cancellationToken)).Projects).Select(project => project.Id);

    private async Task<IReadOnlyList<ReportGroup>> GroupByTeamAsync(GroupedWork work, CancellationToken cancellationToken)
    {
        CountedWork counted = work.Counted;
        IQueryable<long> askIds = work.Asks.Select(ask => ask.Id);
        List<NamedFinding> held = await db.HeldAsks().Where(ask => askIds.Contains(ask.Ask.Id))
            .Join(db.Teams, ask => ask.TeamId, team => team.Id, (ask, team) => new NamedFinding(ask.Ask.Id, team.Id, team.Name, true)).ToListAsync(cancellationToken);
        long[] teamIds = counted.Parts.Select(part => part.TeamId).OfType<long>().Distinct().ToArray();
        List<NamedFinding> teams = await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(team => new NamedFinding(team.Id, team.Id, team.Name, true)).ToListAsync(cancellationToken);
        return Group(new Placed<CycleTime>(counted.Parts, part => part.TeamId ?? 0, new RowPlaces(teams.Select(FoundRow.From).ToList(), NO_IDS)),
            new Placed<CountedAsk>(counted.Reviews, ask => ask.Times.Id, new RowPlaces(held.Select(FoundRow.From).ToList(), NO_IDS)));
    }

    private async Task<IReadOnlyList<ReportGroup>> GroupByReviewAsync(GroupedWork work, CancellationToken cancellationToken)
    {
        CountedWork counted = work.Counted;
        IQueryable<long> taskIds = work.CompletedIds;
        List<ReviewFinding> onTasks = await db.Deliverables.Where(deliverable => taskIds.Contains(deliverable.Review.TaskId))
            .Select(deliverable => new ReviewFinding(deliverable.Review.TaskId, ReviewKind.WorkReview, deliverable.TypeName,
                deliverable.Kind != null ? deliverable.Kind.Name : string.Empty, deliverable.Kind != null ? deliverable.Kind.Carries : (DeliverableCarries?)null)).ToListAsync(cancellationToken);
        onTasks.AddRange(await db.DecisionRequests.Where(request => taskIds.Contains(request.TaskId))
            .Select(request => new ReviewFinding(request.TaskId, ReviewKind.DecisionRequest, request.TypeName, string.Empty, null)).ToListAsync(cancellationToken));
        List<ReviewFinding> asked = await work.Asks
            .Select(ask => new ReviewFinding(ask.Id, ask.DecisionRoundId != null ? ReviewKind.DecisionRequest : ReviewKind.WorkReview,
                ask.DecisionRound != null ? ask.DecisionRound.Request.TypeName : ask.ReviewRound!.Deliverable.TypeName,
                ask.ReviewRound!.Deliverable.Kind != null ? ask.ReviewRound.Deliverable.Kind.Name : string.Empty,
                ask.ReviewRound.Deliverable.Kind != null ? ask.ReviewRound.Deliverable.Kind.Carries : (DeliverableCarries?)null)).ToListAsync(cancellationToken);
        return Group(new Placed<CycleTime>(counted.Tasks, task => task.TaskId, new RowPlaces(onTasks.Select(FoundRow.From).ToList(), NO_IDS)),
            new Placed<CountedAsk>(counted.Reviews, ask => ask.Times.Id, new RowPlaces(asked.Select(FoundRow.From).ToList(), NO_IDS)));
    }

    /// <summary>The groups by what a task has through the projects that list it, its reviews beside it.</summary>
    private async Task<IReadOnlyList<ReportGroup>> GroupByTaskAsync(GroupedWork work, ReportGroupBy by, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = await ReadableAsync(work.Work, cancellationToken);
        IQueryable<long> taskIds = work.TaskIds;
        HashSet<long> counted = work.Counted.TaskIds.ToHashSet();
        IQueryable<TaskListing> listings = db.TaskListings();
        List<long> readableIds = await listings.Where(listing => taskIds.Contains(listing.TaskId) && readable.Contains(listing.ProjectId)).Select(listing => listing.TaskId).Distinct().ToListAsync(cancellationToken);
        HashSet<long> privateIds = counted.Except(readableIds).ToHashSet();
        IQueryable<NamedFinding> findings = by.Grouping switch
        {
            ReportGrouping.Tag => TagsOf(taskIds, readable),
            ReportGrouping.Field => ValuesOf(taskIds, new ReadField(by.Folded.FieldName!, readable)),
            _ => ProjectsOf(taskIds, readable),
        };
        List<FoundRow> found = (await findings.ToListAsync(cancellationToken)).Where(finding => counted.Contains(finding.ItemId))
            .Select(finding => by.Grouping == ReportGrouping.Field ? FoundRow.FromOption(finding) : FoundRow.From(finding)).ToList();
        RowPlaces places = new(found, privateIds);
        return Group(new Placed<CycleTime>(work.Counted.Tasks, task => task.TaskId, places), new Placed<CountedAsk>(work.Counted.Reviews, ask => ask.TaskId, places));
    }

    private IQueryable<NamedFinding> ProjectsOf(IQueryable<long> taskIds, IQueryable<long> readable)
    {
        IQueryable<TaskListing> listings = db.TaskListings();
        return from listing in listings
               join project in db.Projects on listing.ProjectId equals project.Id
               where taskIds.Contains(listing.TaskId)
               select new NamedFinding(listing.TaskId, project.Id, project.Name, readable.Contains(project.Id));
    }

    /// <summary>The Tags the tasks show, each through a project that lists both.</summary>
    private IQueryable<NamedFinding> TagsOf(IQueryable<long> taskIds, IQueryable<long> readable)
    {
        IQueryable<TaskListing> listings = db.TaskListings();
        return from tagged in db.TaskTags
               join listing in listings on tagged.TaskId equals listing.TaskId
               join listed in db.ProjectTags on new { listing.ProjectId, tagged.TagId } equals new { listed.ProjectId, listed.TagId }
               where taskIds.Contains(tagged.TaskId)
               select new NamedFinding(tagged.TaskId, tagged.TagId, tagged.Tag.Name, readable.Contains(listed.ProjectId));
    }

    /// <summary>The options the tasks have in the dropdown fields <paramref name="field" /> names, of the projects that list them.</summary>
    private IQueryable<NamedFinding> ValuesOf(IQueryable<long> taskIds, ReadField field)
    {
        (string fieldName, IQueryable<long> readable) = field;
        IQueryable<TaskListing> listings = db.TaskListings();
        return from value in db.TaskFieldValues
               join listing in listings on new { value.TaskId, value.CustomField.ProjectId } equals new { listing.TaskId, listing.ProjectId }
               where taskIds.Contains(value.TaskId) && value.CustomField.Kind == CustomFieldKind.Dropdown && !value.CustomField.IsOffList && value.CustomField.Name.ToLower() == fieldName
                     && value.OptionId != null
               select new NamedFinding(value.TaskId, value.OptionId!.Value, value.Option!.Name, readable.Contains(listing.ProjectId));
    }

    /// <summary>Items and the rows they stand in, found by the id <paramref name="IdOf" /> tells.</summary>
    private readonly record struct Placed<TItem>(IReadOnlyList<TItem> Items, Func<TItem, long> IdOf, RowPlaces Places)
    {
        /// <summary>The items by the folded key of each row they stand in.</summary>
        public ILookup<ReportRowKey, TItem> ByRow()
        {
            (Func<TItem, long> idOf, RowPlaces places) = (IdOf, Places);
            return Items.SelectMany(item => places.Of(idOf(item)).Select(key => (Key: key, Item: item))).ToLookup(row => row.Key, row => row.Item);
        }
    }

    /// <summary>The name of a Custom field in lower case, and the ids of the projects the caller may read it in.</summary>
    private readonly record struct ReadField(string Name, IQueryable<long> ProjectIds);
}
