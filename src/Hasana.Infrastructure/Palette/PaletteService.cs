using Hasana.Application.Palette;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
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

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(form.Text);
        if (terms.Count == 0)
            return [];

        MentionableItems items = new(db, scope, null);
        MentionWords words = new(form.Text.Trim(), terms);
        return
        [
            .. await DescribeProjectsAsync(await FirstOfAsync(ProjectsOf(scope), words, cancellationToken), cancellationToken),
            .. (await FirstOfAsync(items.Of(MentionKind.Team), words, cancellationToken)).Select(team => ItemOf(team, null)),
            .. await DescribeAsync(await FirstOfAsync(items.Of(MentionKind.Person), words, cancellationToken),
                db.People.Select(person => new Placed { Id = person.Id, Place = person.Email }), cancellationToken),
            .. await DescribeTasksAsync(await FirstOfAsync(items.Tasks, words, cancellationToken), scope, cancellationToken),
            .. await DescribeAsync(await FirstOfAsync(items.Of(MentionKind.Portfolio), words, cancellationToken),
                db.Portfolios.Select(portfolio => new Placed { Id = portfolio.Id, Place = portfolio.Team.Name }), cancellationToken),
        ];
    }

    private static PaletteKind KindOf(MentionKind kind) => kind switch
    {
        MentionKind.Project => PaletteKind.Project,
        MentionKind.Team => PaletteKind.Team,
        MentionKind.Person => PaletteKind.Person,
        MentionKind.Task => PaletteKind.Task,
        MentionKind.Portfolio => PaletteKind.Portfolio,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static PaletteItem ItemOf(MentionCandidate found, string? place) =>
        new() { Kind = KindOf(found.Kind), Id = found.Id, Name = found.Name, Place = place, IsClosed = found.IsClosed };

    private static long[] IdsOf(IReadOnlyList<MentionCandidate> found) => found.Select(item => item.Id).ToArray();

    /// <summary>The first few of <paramref name="items" /> whose name has every word, the open ones first and the best match first among each.</summary>
    private static Task<List<MentionCandidate>> FirstOfAsync(IQueryable<MentionCandidate> items, MentionWords words, CancellationToken cancellationToken) =>
        items.Rank(words)
            .OrderBy(ranked => ranked.Item.IsClosed)
            .ThenBy(ranked => ranked.Match)
            .ThenByDescending(ranked => ranked.Item.IsPreferred)
            .ThenBy(ranked => ranked.Item.Name)
            .ThenBy(ranked => ranked.Item.Id)
            .Take(PaletteForm.MAX_COUNT).Select(ranked => ranked.Item).ToListAsync(cancellationToken);

    /// <summary>The projects the person may read, those they pinned preferred.</summary>
    private IQueryable<MentionCandidate> ProjectsOf(ReadScope scope) => db.Projects.Where(scope.Projects).Select(project => new MentionCandidate
    {
        Kind = MentionKind.Project,
        Id = project.Id,
        Name = project.Name,
        SearchText = project.SearchText,
        IsClosed = project.IsArchived,
        IsPreferred = db.ProjectPins.Any(pin => pin.PersonId == scope.PersonId && pin.ProjectId == project.Id),
    });

    /// <summary>The tasks and projects among the latest of <paramref name="opened" /> that the person may still read, in the same order.</summary>
    private async Task<IReadOnlyList<PaletteItem>> FindRecentAsync(IReadOnlyList<MentionLink> opened, ReadScope scope, CancellationToken cancellationToken)
    {
        List<MentionLink> links = opened.Where(link => link.Kind is MentionKind.Task or MentionKind.Project).Distinct().Take(PaletteForm.MAX_RECENT_COUNT).ToList();
        long[] taskIds = links.IdsOf(MentionKind.Task);
        long[] projectIds = links.IdsOf(MentionKind.Project);
        List<MentionCandidate> tasks = taskIds.Length == 0 ? [] : await new MentionableItems(db, scope, null).Tasks.Where(task => taskIds.Contains(task.Id)).ToListAsync(cancellationToken);
        List<MentionCandidate> projects = projectIds.Length == 0 ? [] : await ProjectsOf(scope).Where(project => projectIds.Contains(project.Id)).ToListAsync(cancellationToken);
        Dictionary<(PaletteKind, long), PaletteItem> found = (await DescribeTasksAsync(tasks, scope, cancellationToken))
            .Concat(await DescribeProjectsAsync(projects, cancellationToken)).ToDictionary(item => (item.Kind, item.Id));
        return links.Select(link => found.GetValueOrDefault((KindOf(link.Kind), link.Id))).OfType<PaletteItem>().ToList();
    }

    /// <summary>The Intakes of the teams the person belongs to other than as a guest, by the team's name.</summary>
    private Task<List<PaletteItem>> ReadIntakesAsync(ReadScope scope, CancellationToken cancellationToken) =>
        db.TeamMemberships.Where(membership => membership.PersonId == scope.PersonId && membership.Role != TeamRole.Guest)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .Select(membership => new PaletteItem { Kind = PaletteKind.Intake, Id = membership.TeamId, Name = membership.Team.Name }).ToListAsync(cancellationToken);

    /// <summary>The person's saved searches in the order they keep them; none for an agent.</summary>
    private async Task<IReadOnlyList<PaletteItem>> ReadSavedSearchesAsync(ReadScope scope, CancellationToken cancellationToken) =>
        session.IsAgent
            ? []
            : await db.SavedSearches.Where(search => search.OwnerId == scope.PersonId).OrderBy(search => search.Position).ThenBy(search => search.Id)
                .Select(search => new PaletteItem { Kind = PaletteKind.SavedSearch, Id = search.Id, Name = search.Name }).ToListAsync(cancellationToken);

    private async Task<IEnumerable<PaletteItem>> DescribeTasksAsync(IReadOnlyList<MentionCandidate> found, ReadScope scope, CancellationToken cancellationToken)
    {
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, IdsOf(found), cancellationToken)).ToDictionary(page => page.Id);
        return found.Where(task => pages.ContainsKey(task.Id))
            .Select(task => ItemOf(task, pages[task.Id].PageProjectName) with { ProjectId = pages[task.Id].PageProjectId });
    }

    private Task<IReadOnlyList<PaletteItem>> DescribeProjectsAsync(IReadOnlyList<MentionCandidate> found, CancellationToken cancellationToken) =>
        DescribeAsync(found, db.Projects.Select(project => new Placed { Id = project.Id, Place = project.Team.Name }), cancellationToken);

    /// <summary><paramref name="found" />, each with what <paramref name="places" /> tells it apart by.</summary>
    private static async Task<IReadOnlyList<PaletteItem>> DescribeAsync(IReadOnlyList<MentionCandidate> found, IQueryable<Placed> places, CancellationToken cancellationToken)
    {
        if (found.Count == 0)
            return [];

        long[] ids = IdsOf(found);
        Dictionary<long, string> known = await places.Where(placed => ids.Contains(placed.Id)).ToDictionaryAsync(placed => placed.Id, placed => placed.Place, cancellationToken);
        return found.Select(item => ItemOf(item, known.GetValueOrDefault(item.Id))).ToList();
    }

    /// <summary>What tells the item with <c>Id</c> from others of its name.</summary>
    private sealed class Placed
    {
        public long Id { get; init; }

        public string Place { get; init; } = string.Empty;
    }
}
