using System.Globalization;
using Hasana.Application.Mentions;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Mentions;

internal sealed class MentionService(HasanaDbContext db, IVisibility visibility) : IMentionService
{
    private const string ANY_TEXT = "%";
    private const char NUMBER_SIGN = '#';

    /// <summary>How many of the caller's last mentioned items are looked through for some they may still read.</summary>
    private const int RECENT_COUNT = 4 * MentionSuggestForm.MAX_COUNT;

    private static readonly WorkStatus[] CLOSED = Enum.GetValues<WorkStatus>().Where(status => status.IsClosed()).ToArray();

    /// <summary>What everybody in the workspace may read, whatever their teams.</summary>
    private static readonly ReadScope ANYBODY = new(ReadScope.NOBODY_ID, new ReadReach(false, [], []));

    public async Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(MentionSuggestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        TaskItem? task = form.TaskId is { } taskId
            ? await db.Tasks.AsNoTracking().Where(scope.Tasks).Include(item => item.Followers).ThenInclude(follower => follower.Person).AsSplitQuery().SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken)
            : null;
        IReadOnlyList<MentionLink> links = string.IsNullOrWhiteSpace(form.Text) ? await FindNearAsync(task, scope, cancellationToken) : await SearchAsync(form, scope, cancellationToken);
        List<MentionSuggestion> suggestions = await DescribeAsync(links, scope, cancellationToken);
        return task is null ? suggestions : await MarkLetInAsync(suggestions, task.Id, cancellationToken);
    }

    public async Task<FoundMention> FindAsync(MentionQuery query, CancellationToken cancellationToken)
    {
        MentionLink link = new(query.Kind, query.Id);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (query.Kind == MentionKind.Task)
        {
            TaskPage? page = (await db.ReadTaskPagesAsync(scope, [query.Id], cancellationToken)).SingleOrDefault();
            return new FoundMention(page is null ? null : new MentionedItem(link, page.Name, page.PageProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, page.Id) : null));
        }

        (string? name, string? path) = query.Kind switch
        {
            MentionKind.Person => (await NameOfAsync(db.People, query.Id, cancellationToken), null),
            MentionKind.Team => (await NameOfAsync(db.Teams, query.Id, cancellationToken), TeamLink.PathOf(query.Id)),
            MentionKind.Project => (await NameOfAsync(db.Projects.Where(scope.Projects), query.Id, cancellationToken), ProjectLink.PathOf(query.Id)),
            MentionKind.Portfolio => (await NameOfAsync(db.Portfolios.Where(scope.Portfolios), query.Id, cancellationToken), PortfolioLink.PathOf(query.Id)),
            _ => (null, null),
        };
        return new FoundMention(name is null ? null : new MentionedItem(link, name, path));
    }

    private static Task<string?> NameOfAsync<T>(IQueryable<T> items, long id, CancellationToken cancellationToken) where T : class, INamed =>
        items.Where(item => item.Id == id).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);

    /// <summary>The number of the task <paramref name="text" /> names, such as 118 or #118, in any digits; null for other words.</summary>
    private static long? NumberIn(string text) =>
        long.TryParse(string.Concat(text.Trim().TrimStart(NUMBER_SIGN).Select(letter => letter.ToWesternDigit())), NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    /// <summary>Whether <paramref name="text" /> asks for a task by its number, as #118 does.</summary>
    private static bool IsNumbered(string text) => text.AsSpan().TrimStart().StartsWith([NUMBER_SIGN]);

    private static IQueryable<MentionCandidate> CandidatesOf<T>(IQueryable<T> items) where T : class, INamed, ISearchable =>
        items.Select(item => new MentionCandidate { Id = item.Id, Name = item.Name, SearchText = item.SearchText, IsClosed = false, IsHere = false });

    /// <summary>The people on <paramref name="task" /> and then what the caller's comments mentioned last, each once and without the caller.</summary>
    private async Task<IReadOnlyList<MentionLink>> FindNearAsync(TaskItem? task, ReadScope scope, CancellationToken cancellationToken)
    {
        long?[] onTask = task is null ? [] : [task.AssigneeId, task.RequesterId, .. task.Followers.OrderBy(follower => follower.Person.Name).Select(follower => (long?)follower.PersonId)];
        var recent = await db.Mentions.Where(mention => mention.Comment.AuthorId == scope.PersonId && mention.Comment.DeletedAt == null)
            .GroupBy(mention => new { mention.Kind, mention.TargetId })
            .Select(group => new { group.Key.Kind, group.Key.TargetId, Last = group.Max(mention => mention.CommentId) })
            .OrderByDescending(mention => mention.Last).Take(RECENT_COUNT).ToListAsync(cancellationToken);
        return onTask.OfType<long>().Select(id => new MentionLink(MentionKind.Person, id))
            .Concat(recent.Select(mention => new MentionLink(mention.Kind, mention.TargetId)))
            .Where(link => link != new MentionLink(MentionKind.Person, scope.PersonId)).Distinct().ToList();
    }

    /// <summary>What the words of <paramref name="form" /> may mean, in the order the menu lists it.</summary>
    private async Task<IReadOnlyList<MentionLink>> SearchAsync(MentionSuggestForm form, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> tasks = db.Tasks.Where(scope.Tasks);
        List<RankedMention> found = new();
        if (NumberIn(form.Text) is { } number)
            found.AddRange(await tasks.Where(task => task.Id == number).Select(task => new RankedMention { Link = new MentionLink(MentionKind.Task, task.Id), Name = task.Name, Match = MentionMatch.Number }).ToListAsync(cancellationToken));

        if (SearchFolding.Terms(form.Text) is { Count: > 0 } terms)
        {
            MentionWords words = new(form.Text.Trim(), terms);
            if (!IsNumbered(form.Text))
                found.AddRange(await RankNamedAsync(scope, words, cancellationToken));

            found.AddRange(await RankAsync(new MentionPool(MentionKind.Task, tasks.Select(task => new MentionCandidate
            {
                Id = task.Id,
                Name = task.Name,
                SearchText = task.NameSearchText,
                IsClosed = CLOSED.Contains(task.Status),
                IsHere = task.ProjectId == form.ProjectId || task.Homes.Any(home => home.ProjectId == form.ProjectId),
            })), words, cancellationToken));
        }

        return RankedMention.InOrder(found).Select(item => item.Link).Distinct().Take(MentionSuggestForm.MAX_COUNT).ToList();
    }

    /// <summary>The people, teams, projects and portfolios <paramref name="words" /> may name.</summary>
    private async Task<List<RankedMention>> RankNamedAsync(ReadScope scope, MentionWords words, CancellationToken cancellationToken) =>
    [
        .. await RankAsync(new MentionPool(MentionKind.Person, CandidatesOf(db.People.Where(person => person.DeactivatedAt == null))), words, cancellationToken),
        .. await RankAsync(new MentionPool(MentionKind.Team, CandidatesOf(db.Teams)), words, cancellationToken),
        .. await RankAsync(new MentionPool(MentionKind.Project, CandidatesOf(db.Projects.Where(scope.Projects).Where(Project.IsActive))), words, cancellationToken),
        .. await RankAsync(new MentionPool(MentionKind.Portfolio, CandidatesOf(db.Portfolios.Where(scope.Portfolios))), words, cancellationToken),
    ];

    /// <summary>The best of <paramref name="pool" /> that have every one of <paramref name="words" />.</summary>
    private static async Task<List<RankedMention>> RankAsync(MentionPool pool, MentionWords words, CancellationToken cancellationToken)
    {
        string typed = words.Typed;
        string start = string.Join(' ', words.Terms.Select(term => term.Variants[0])) + ANY_TEXT;
        string laterStart = $"{ANY_TEXT} {start}";
        return await pool.Candidates.MatchingAll(item => item.SearchText, words.Terms)
            .Select(item => new
            {
                Item = item,
                Match = SearchFunctions.Unaccent(item.Name).ToLower() == SearchFunctions.Unaccent(typed).ToLower() ? MentionMatch.Whole
                    : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(start)) ? MentionMatch.Start
                    : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(laterStart)) ? MentionMatch.Word
                    : MentionMatch.Other,
            })
            .OrderBy(ranked => ranked.Item.IsClosed).ThenBy(ranked => ranked.Match).ThenByDescending(ranked => ranked.Item.IsHere).ThenBy(ranked => ranked.Item.Name).ThenBy(ranked => ranked.Item.Id)
            .Take(MentionSuggestForm.MAX_COUNT)
            .Select(ranked => new RankedMention
            {
                Link = new MentionLink(pool.Kind, ranked.Item.Id),
                Name = ranked.Item.Name,
                Match = ranked.Match,
                IsClosed = ranked.Item.IsClosed,
                IsHere = ranked.Item.IsHere,
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>The first of <paramref name="links" /> the caller may mention, in the same order, with their names and what tells them apart.</summary>
    private async Task<List<MentionSuggestion>> DescribeAsync(IReadOnlyList<MentionLink> links, ReadScope scope, CancellationToken cancellationToken)
    {
        List<MentionSuggestion> found = new();
        long[] personIds = links.IdsOf(MentionKind.Person);
        found.AddRange(await db.People.Where(person => personIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => new MentionSuggestion
        {
            Link = new MentionLink(MentionKind.Person, person.Id),
            Name = person.Name,
            Places = db.TeamMemberships.Where(membership => membership.PersonId == person.Id).OrderBy(membership => membership.Team.Name).Select(membership => membership.Team.Name).ToList(),
        }).ToListAsync(cancellationToken));
        found.AddRange(await DescribeNamedAsync(db.Teams, (MentionKind.Team, links.IdsOf(MentionKind.Team)), cancellationToken));
        found.AddRange(await DescribeNamedAsync(db.Projects.Where(scope.Projects).Where(Project.IsActive), (MentionKind.Project, links.IdsOf(MentionKind.Project)), cancellationToken));
        found.AddRange(await DescribeNamedAsync(db.Portfolios.Where(scope.Portfolios), (MentionKind.Portfolio, links.IdsOf(MentionKind.Portfolio)), cancellationToken));
        long[] taskIds = links.IdsOf(MentionKind.Task);
        HashSet<long> closed = (await db.Tasks.Where(task => taskIds.Contains(task.Id) && CLOSED.Contains(task.Status)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        found.AddRange((await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken)).Select(page => new MentionSuggestion
        {
            Link = new MentionLink(MentionKind.Task, page.Id),
            Name = page.Name,
            Places = page.PageProjectName is { } project ? [project] : [],
            IsClosed = closed.Contains(page.Id),
        }));
        Dictionary<MentionLink, MentionSuggestion> byLink = found.ToDictionary(item => item.Link);
        return links.Where(byLink.ContainsKey).Take(MentionSuggestForm.MAX_COUNT).Select(link => byLink[link]).ToList();
    }

    private static async Task<List<MentionSuggestion>> DescribeNamedAsync<T>(IQueryable<T> items, (MentionKind Kind, long[] Ids) named, CancellationToken cancellationToken) where T : class, INamed =>
        named.Ids.Length == 0
            ? []
            : await items.Where(item => named.Ids.Contains(item.Id)).Select(item => new MentionSuggestion { Link = new MentionLink(named.Kind, item.Id), Name = item.Name }).ToListAsync(cancellationToken);

    /// <summary><paramref name="suggestions" /> with the people marked who cannot read the task <paramref name="taskId" /> yet.</summary>
    private async Task<IReadOnlyList<MentionSuggestion>> MarkLetInAsync(List<MentionSuggestion> suggestions, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (suggestions.TrueForAll(item => item.Link.Kind != MentionKind.Person) || await task.AnyAsync(ANYBODY.Tasks, cancellationToken))
            return suggestions;

        List<MentionSuggestion> marked = new();
        foreach (MentionSuggestion item in suggestions)
        {
            bool isLetIn = item.Link.Kind == MentionKind.Person && !await task.AnyAsync((await visibility.GetScopeOfAsync(item.Link.Id, cancellationToken)).Tasks, cancellationToken);
            marked.Add(isLetIn ? item with { IsLetIn = true } : item);
        }

        return marked;
    }

    /// <summary>The rows of one kind that a Mention may name.</summary>
    private sealed record MentionPool(MentionKind Kind, IQueryable<MentionCandidate> Candidates);

    /// <summary>The words typed, as written and as search looks for them.</summary>
    private sealed record MentionWords(string Typed, IReadOnlyList<SearchTerm> Terms);
}
