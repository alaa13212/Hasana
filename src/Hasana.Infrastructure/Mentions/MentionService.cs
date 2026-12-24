using System.Globalization;
using Hasana.Application.Mentions;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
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

    /// <summary>What everybody in the workspace may read, whatever their teams.</summary>
    private static readonly ReadScope ANYBODY = new(ReadScope.NOBODY_ID, new ReadReach(false, [], []));

    public async Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(MentionSuggestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        TaskItem? task = form.TaskId is { } taskId
            ? await db.Tasks.AsNoTracking().Where(scope.Tasks).Include(item => item.Followers).ThenInclude(follower => follower.Person).AsSplitQuery().SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken)
            : null;
        MentionableItems items = new(db, scope, form.ProjectId);
        Writing writing = new(scope, task);
        IReadOnlyList<MentionCandidate> found = string.IsNullOrWhiteSpace(form.Text) ? await FindNearAsync(items, writing, cancellationToken) : await SearchAsync(form.Text, items, cancellationToken);
        return await DescribeAsync(found, writing, cancellationToken);
    }

    public async Task<FoundMention> FindAsync(MentionQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (query.Kind == MentionKind.Task)
        {
            TaskPage? page = (await db.ReadTaskPagesAsync(scope, [query.Id], cancellationToken)).SingleOrDefault();
            return new FoundMention(page is null ? null : new MentionedItem(page.Name, page.PageProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, page.Id) : null));
        }

        (string? name, string? path) = query.Kind switch
        {
            MentionKind.Person => (await NameOfAsync(db.People, query.Id, cancellationToken), PersonLink.PathOf(query.Id)),
            MentionKind.Team => (await NameOfAsync(db.Teams, query.Id, cancellationToken), TeamLink.PathOf(query.Id)),
            MentionKind.Project => (await NameOfAsync(db.Projects.Where(scope.Projects), query.Id, cancellationToken), ProjectLink.PathOf(query.Id)),
            MentionKind.Portfolio => (await NameOfAsync(db.Portfolios.Where(scope.Portfolios), query.Id, cancellationToken), PortfolioLink.PathOf(query.Id)),
            _ => (null, null),
        };
        return new FoundMention(name is null ? null : new MentionedItem(name, path));
    }

    private static Task<string?> NameOfAsync<T>(IQueryable<T> items, long id, CancellationToken cancellationToken) where T : class, INamed =>
        items.Where(item => item.Id == id).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);

    /// <summary>The number of the task <paramref name="text" /> names, such as 118 or #118, in any digits; null for other words.</summary>
    private static long? NumberIn(string text) =>
        long.TryParse(string.Concat(text.Trim().TrimStart(NUMBER_SIGN).Select(letter => letter.ToWesternDigit())), NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    /// <summary>Whether <paramref name="text" /> asks for a task by its number, as #118 does.</summary>
    private static bool IsNumbered(string text) => text.AsSpan().TrimStart().StartsWith([NUMBER_SIGN]);

    /// <summary>Those of <paramref name="items" /> that have every one of <paramref name="words" />, with how well they match.</summary>
    private static IQueryable<RankedMention> Rank(IQueryable<MentionCandidate> items, MentionWords words)
    {
        string typed = words.Typed;
        string start = string.Join(' ', words.Terms.Select(term => term.Variants[0])) + ANY_TEXT;
        string laterStart = $"{ANY_TEXT} {start}";
        return items.MatchingAll(item => item.SearchText, words.Terms).Select(item => new RankedMention
        {
            Item = item,
            Match = SearchFunctions.Unaccent(item.Name).ToLower() == SearchFunctions.Unaccent(typed).ToLower() ? MentionMatch.Whole
                : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(start)) ? MentionMatch.Start
                : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(laterStart)) ? MentionMatch.Word
                : MentionMatch.Other,
        });
    }

    /// <summary>What <paramref name="text" /> may mean among <paramref name="items" />, in the order the menu lists it.</summary>
    private static async Task<IReadOnlyList<MentionCandidate>> SearchAsync(string text, MentionableItems items, CancellationToken cancellationToken)
    {
        long? number = NumberIn(text);
        List<IQueryable<RankedMention>> found = new();
        if (number is not null)
            found.Add(items.Tasks.Where(task => task.Id == number).Select(task => new RankedMention { Item = task, Match = MentionMatch.Number }));

        if (SearchFolding.Terms(text) is { Count: > 0 } terms)
        {
            MentionWords words = new(text.Trim(), terms);
            found.Add(Rank(items.Tasks.Where(task => number == null || task.Id != number), words));
            if (!IsNumbered(text))
                found.AddRange(items.Others.Select(others => Rank(others, words)));
        }

        if (found.Count == 0)
            return [];

        return await found.Aggregate(Queryable.Concat)
            .OrderBy(ranked => ranked.Match != MentionMatch.Number)
            .ThenBy(ranked => ranked.Item.IsClosed)
            .ThenBy(ranked => ranked.Match)
            .ThenBy(ranked => ranked.Item.Kind != MentionKind.Person)
            .ThenByDescending(ranked => ranked.Item.IsHere)
            .ThenBy(ranked => ranked.Item.Name)
            .ThenBy(ranked => ranked.Item.Id)
            .Take(MentionSuggestForm.MAX_COUNT).Select(ranked => ranked.Item).ToListAsync(cancellationToken);
    }

    /// <summary>The people on the task written on and then what the writer's comments mentioned last, each once and without the writer.</summary>
    private async Task<IReadOnlyList<MentionCandidate>> FindNearAsync(MentionableItems items, Writing writing, CancellationToken cancellationToken)
    {
        long?[] onTask = writing.Task is not { } task ? [] : [task.AssigneeId, task.RequesterId, .. task.Followers.OrderBy(follower => follower.Person.Name, StringComparer.CurrentCultureIgnoreCase).Select(follower => (long?)follower.PersonId)];
        var recent = await db.Mentions.Where(mention => mention.Comment.AuthorId == writing.Scope.PersonId && mention.Comment.DeletedAt == null)
            .GroupBy(mention => new { mention.Kind, mention.TargetId })
            .Select(group => new { group.Key.Kind, group.Key.TargetId, Last = group.Max(mention => mention.CommentId) })
            .OrderByDescending(mention => mention.Last).Take(RECENT_COUNT).ToListAsync(cancellationToken);
        List<MentionLink> near = onTask.OfType<long>().Select(id => new MentionLink(MentionKind.Person, id))
            .Concat(recent.Select(mention => new MentionLink(mention.Kind, mention.TargetId)))
            .Where(link => link != new MentionLink(MentionKind.Person, writing.Scope.PersonId)).Distinct().ToList();
        return await items.FirstOfAsync(near, cancellationToken);
    }

    /// <summary><paramref name="found" /> with what tells each apart, and whether a Mention lets a person read the task written on.</summary>
    private async Task<IReadOnlyList<MentionSuggestion>> DescribeAsync(IReadOnlyList<MentionCandidate> found, Writing writing, CancellationToken cancellationToken)
    {
        long[] personIds = found.Select(item => item.Link).IdsOf(MentionKind.Person);
        ILookup<long, string> teams = personIds.Length == 0
            ? Enumerable.Empty<long>().ToLookup(id => id, _ => string.Empty)
            : (await db.TeamMemberships.Where(membership => personIds.Contains(membership.PersonId)).OrderBy(membership => membership.Team.Name)
                .Select(membership => new { membership.PersonId, membership.Team.Name }).ToListAsync(cancellationToken)).ToLookup(membership => membership.PersonId, membership => membership.Name);
        Dictionary<long, string?> projects = (await db.ReadTaskPagesAsync(writing.Scope, found.Select(item => item.Link).IdsOf(MentionKind.Task), cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectName);
        IReadOnlySet<long> letIn = writing.Task is { } task ? await FindLetInAsync(personIds, task.Id, cancellationToken) : new HashSet<long>();
        return found.Select(item => item.Kind switch
        {
            MentionKind.Person => MentionSuggestion.OfPerson(new MentionablePerson(item.Id, item.Name, teams[item.Id].ToList(), letIn.Contains(item.Id))),
            MentionKind.Task => MentionSuggestion.OfTask(new MentionableTask(item.Id, item.Name, projects.GetValueOrDefault(item.Id), item.IsClosed)),
            _ => MentionSuggestion.Of(item.Link, item.Name),
        }).ToList();
    }

    /// <summary>Those of <paramref name="personIds" /> who cannot read the task with <paramref name="taskId" /> yet.</summary>
    private async Task<IReadOnlySet<long>> FindLetInAsync(long[] personIds, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (personIds.Length == 0 || await task.AnyAsync(ANYBODY.Tasks, cancellationToken))
            return new HashSet<long>();

        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(personIds, cancellationToken);
        List<long> readers = await scopes.Select(scope => task.Where(scope.Tasks).Select(_ => scope.PersonId)).Aggregate(Queryable.Concat).ToListAsync(cancellationToken);
        return personIds.Except(readers).ToHashSet();
    }

    /// <summary>The words typed, as written and as search looks for them.</summary>
    private sealed record MentionWords(string Typed, IReadOnlyList<SearchTerm> Terms);

    /// <summary>What the writer may read and the task they write on; null for a text on no task.</summary>
    private readonly record struct Writing(ReadScope Scope, TaskItem? Task);
}
