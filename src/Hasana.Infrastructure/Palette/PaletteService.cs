using Hasana.Application.Palette;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Pins;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Mentions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Palette;

internal sealed class PaletteService(HasanaDbContext db, IVisibility visibility, ICurrentSession session) : IPaletteService
{
    public async Task<IReadOnlyList<PaletteItem>> FindAsync(PaletteForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(form.Text))
        {
            return
            [
                .. await FindRecentAsync(form.Recent, scope, cancellationToken),
                .. await ReadIntakesAsync(scope, cancellationToken),
                .. await ReadSavedSearchesAsync(scope, cancellationToken),
            ];
        }

        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(form.Text);
        if (terms.Count == 0)
            return [];

        MentionableItems items = new(db, scope, null);
        Typed typed = new(new MentionWords(form.Text.Trim(), terms), form.Recent.Take(PaletteForm.MAX_RECENT_COUNT).ToList());
        IQueryable<Pin> pins = db.Pins.Where(pin => pin.PersonId == scope.PersonId);
        return
        [
            .. await DescribeProjectsAsync(await FirstOfAsync(ProjectsOf(scope), typed.Among(MentionKind.Project), cancellationToken), cancellationToken),
            .. (await FirstOfAsync(Pinnable(items.Of(MentionKind.Team), pins.Select(pin => pin.TeamId)), typed.Among(null), cancellationToken))
                .Select(team => PaletteItem.From(team.Item, team.ReadoutOf(PaletteKind.Team))),
            .. await DescribeAsync(await FirstOfAsync(items.Of(MentionKind.Person), typed.Among(null), cancellationToken),
                new Places(PaletteKind.Person, db.People.Select(person => new Placed { Id = person.Id, Place = person.Email })), cancellationToken),
            .. await DescribeTasksAsync(await FirstOfAsync(items.Tasks.RankTasks(typed.Words), typed.Among(MentionKind.Task), cancellationToken), scope, cancellationToken),
            .. await DescribeAsync(await FirstOfAsync(Pinnable(items.Of(MentionKind.Portfolio), pins.Select(pin => pin.PortfolioId)), typed.Among(null), cancellationToken),
                new Places(PaletteKind.Portfolio, db.Portfolios.Select(portfolio => new Placed { Id = portfolio.Id, Place = portfolio.Team.Name })), cancellationToken),
            .. await DescribeAsync(await FirstOfAsync(GoalsOf(scope), typed.Among(null), cancellationToken),
                new Places(PaletteKind.Goal, db.Goals.Select(goal => new Placed { Id = goal.Id, Place = goal.Team == null ? null : goal.Team.Name })), cancellationToken),
            .. await DescribeAsync(await FirstOfAsync(FormsOf(scope), typed.Among(null), cancellationToken),
                new Places(PaletteKind.Form, db.Forms.Select(item => new Placed { Id = item.Id, Place = item.Project.Team.Name, LinkKey = item.LinkKey })), cancellationToken),
        ];
    }

    private static PaletteKind KindOf(MentionKind kind) => kind switch
    {
        MentionKind.Project => PaletteKind.Project,
        MentionKind.Task => PaletteKind.Task,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static long[] IdsOf(IReadOnlyList<Found> found) => found.Select(item => item.Item.Id).ToArray();

    /// <summary>The first few of <paramref name="items" /> whose name has every one of the words of <paramref name="sought" />, the best match first.</summary>
    private static Task<IReadOnlyList<Found>> FirstOfAsync<T>(IQueryable<T> items, Sought sought, CancellationToken cancellationToken) where T : NamedCandidate =>
        FirstOfAsync(items.Rank(sought.Words), sought, cancellationToken);

    /// <summary>The first few of <paramref name="found" /> by <see cref="PaletteRank" />, then the open ones before the closed and the pinned before the others.</summary>
    private static async Task<IReadOnlyList<Found>> FirstOfAsync<T>(IQueryable<RankedCandidate<T>> found, Sought sought, CancellationToken cancellationToken) where T : NamedCandidate
    {
        long[] opened = sought.OpenedIds;
        List<RankedCandidate<T>> first = await found
            .OrderBy(ranked => ranked.Match == NameMatch.Number ? PaletteRank.NUMBERED : (int)ranked.Match * PaletteRank.STEP - (opened.Contains(ranked.Item.Id) ? PaletteRank.OPENED_LATELY_LIFT : 0))
            .ThenBy(ranked => ranked.Item.IsClosed)
            .ThenByDescending(ranked => ranked.Item.IsPreferred)
            .ThenBy(ranked => ranked.Item.Name)
            .ThenBy(ranked => ranked.Item.Id)
            .Take(PaletteForm.MAX_COUNT).ToListAsync(cancellationToken);
        return first.Select(ranked => new Found(ranked.Item, sought.Words.MatchOf(ranked))).ToList();
    }

    /// <summary><paramref name="items" />, those with one of <paramref name="pinnedIds" /> preferred.</summary>
    private static IQueryable<NamedCandidate> Pinnable(IQueryable<NamedCandidate> items, IQueryable<long?> pinnedIds) => items.Select(item => new NamedCandidate
    {
        Id = item.Id,
        Name = item.Name,
        SearchText = item.SearchText,
        IsClosed = item.IsClosed,
        IsPreferred = pinnedIds.Contains(item.Id),
    });

    /// <summary>The projects the person may read, those they pinned preferred.</summary>
    private IQueryable<MentionCandidate> ProjectsOf(ReadScope scope) => db.Projects.Where(scope.Projects).Select(project => new MentionCandidate
    {
        Kind = MentionKind.Project,
        Id = project.Id,
        Name = project.Name,
        SearchText = project.SearchText,
        IsClosed = project.IsArchived,
        IsPreferred = db.Pins.Any(pin => pin.PersonId == scope.PersonId && pin.ProjectId == project.Id),
    });

    /// <summary>The goals the person may read.</summary>
    private IQueryable<NamedCandidate> GoalsOf(ReadScope scope) => db.Goals.Where(scope.Goals)
        .Select(goal => new NamedCandidate { Id = goal.Id, Name = goal.Name, SearchText = goal.NameSearchText, IsClosed = goal.ClosingUpdateId != null, IsPreferred = false });

    /// <summary>The Forms the person finds by name.</summary>
    private IQueryable<NamedCandidate> FormsOf(ReadScope scope) => db.Forms.Where(Form.IsFoundBy(scope))
        .Select(form => new NamedCandidate { Id = form.Id, Name = form.Name, SearchText = form.SearchText, IsClosed = false, IsPreferred = false });

    /// <summary>The tasks and projects among the latest of <paramref name="opened" /> that the person may still read, in the same order.</summary>
    private async Task<IReadOnlyList<PaletteItem>> FindRecentAsync(IReadOnlyList<MentionLink> opened, ReadScope scope, CancellationToken cancellationToken)
    {
        List<MentionLink> links = opened.Where(link => link.Kind is MentionKind.Task or MentionKind.Project).Distinct().Take(PaletteForm.MAX_RECENT_COUNT).ToList();
        long[] taskIds = links.IdsOf(MentionKind.Task);
        long[] projectIds = links.IdsOf(MentionKind.Project);
        List<MentionCandidate> tasks = taskIds.Length == 0 ? [] : await new MentionableItems(db, scope, null).Tasks.Where(task => taskIds.Contains(task.Id)).ToListAsync(cancellationToken);
        List<MentionCandidate> projects = projectIds.Length == 0 ? [] : await ProjectsOf(scope).Where(project => projectIds.Contains(project.Id)).ToListAsync(cancellationToken);
        Dictionary<(PaletteKind, long), PaletteItem> found = (await DescribeTasksAsync(tasks.Select(Found.Unasked).ToList(), scope, cancellationToken))
            .Concat(await DescribeProjectsAsync(projects.Select(Found.Unasked).ToList(), cancellationToken)).ToDictionary(item => (item.Kind, item.Id));
        return links.Select(link => found.GetValueOrDefault((KindOf(link.Kind), link.Id))).OfType<PaletteItem>().ToList();
    }

    /// <summary>The Intakes of the teams in use the person belongs to other than as a guest, by the team's name.</summary>
    private Task<List<PaletteItem>> ReadIntakesAsync(ReadScope scope, CancellationToken cancellationToken) =>
        db.TeamMemberships.OfTeamsInUse().Where(membership => membership.PersonId == scope.PersonId && membership.Role != TeamRole.Guest)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .Select(PaletteItem.FROM_INTAKE).ToListAsync(cancellationToken);

    /// <summary>The person's saved searches in the order they keep them; none for an agent.</summary>
    private async Task<IReadOnlyList<PaletteItem>> ReadSavedSearchesAsync(ReadScope scope, CancellationToken cancellationToken) =>
        session.IsAgent
            ? []
            : await db.SavedSearches.Where(search => search.OwnerId == scope.PersonId).OrderBy(search => search.Position).ThenBy(search => search.Id)
                .Select(PaletteItem.FROM_SAVED_SEARCH).ToListAsync(cancellationToken);

    private async Task<IEnumerable<PaletteItem>> DescribeTasksAsync(IReadOnlyList<Found> found, ReadScope scope, CancellationToken cancellationToken)
    {
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, IdsOf(found), cancellationToken)).ToDictionary(page => page.Id);
        return found.Where(task => pages.ContainsKey(task.Item.Id))
            .Select(task => PaletteItem.From(task.Item, task.ReadoutOf(PaletteKind.Task) with { Place = pages[task.Item.Id].PageProjectName, ProjectId = pages[task.Item.Id].PageProjectId }));
    }

    private Task<IReadOnlyList<PaletteItem>> DescribeProjectsAsync(IReadOnlyList<Found> found, CancellationToken cancellationToken) =>
        DescribeAsync(found, new Places(PaletteKind.Project, db.Projects.Select(project => new Placed { Id = project.Id, Place = project.Team.Name })), cancellationToken);

    /// <summary><paramref name="found" />, each with what <paramref name="places" /> tells it apart by, without those gone since they were found.</summary>
    private static async Task<IReadOnlyList<PaletteItem>> DescribeAsync(IReadOnlyList<Found> found, Places places, CancellationToken cancellationToken)
    {
        if (found.Count == 0)
            return [];

        long[] ids = IdsOf(found);
        Dictionary<long, Placed> known = await places.Rows.Where(placed => ids.Contains(placed.Id)).ToDictionaryAsync(placed => placed.Id, cancellationToken);
        return found.Where(item => known.ContainsKey(item.Item.Id))
            .Select(item => PaletteItem.From(item.Item, item.ReadoutOf(places.Kind) with { Place = known[item.Item.Id].Place, LinkKey = known[item.Item.Id].LinkKey })).ToList();
    }

    /// <summary>An item that is listed; <c>Match</c> is null while nothing is typed.</summary>
    private sealed record Found(NamedCandidate Item, NameMatch? Match)
    {
        /// <summary><paramref name="item" />, listed while nothing is typed.</summary>
        public static Found Unasked(NamedCandidate item) => new(item, null);

        /// <summary>What an item of <paramref name="kind" /> shows, without where it is.</summary>
        public PaletteItemReadout ReadoutOf(PaletteKind kind) => new(kind, Item.IsClosed, null, IsPinned: Item.IsPreferred, Match: Match);
    }

    /// <summary>What tells the item with <c>Id</c> from others of its name.</summary>
    private sealed class Placed
    {
        public long Id { get; init; }

        public string? Place { get; init; }

        /// <summary>What the link of a Form names it by; null for another kind.</summary>
        public Guid? LinkKey { get; init; }
    }

    /// <summary>What tells the items of <c>Kind</c> apart.</summary>
    private readonly record struct Places(PaletteKind Kind, IQueryable<Placed> Rows);

    /// <summary>The words typed, and the ids of what the person opened lately of the kind they are looked for in.</summary>
    private readonly record struct Sought(MentionWords Words, long[] OpenedIds);

    /// <summary>The words typed and what the person opened lately.</summary>
    private readonly record struct Typed(MentionWords Words, IReadOnlyList<MentionLink> Opened)
    {
        /// <summary>The words as looked for among the items of <paramref name="kind" />, null for a kind never counted as opened lately.</summary>
        public Sought Among(MentionKind? kind) => new(Words, kind is { } counted ? Opened.IdsOf(counted) : []);
    }
}
