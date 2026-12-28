using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the tasks a person may read that have every word a search looks for somewhere in their texts.</summary>
internal sealed class TaskSearch(HasanaDbContext db)
{
    /// <summary>How many places a word may be found in for the tasks holding it to be looked up by their ids.</summary>
    private const int RARE_LIMIT = 1000;

    /// <summary>How many of the newest tasks have their names compared with a word that may be misspelled.</summary>
    private const int LIKE_LIMIT = 20_000;

    /// <summary>How many words of a search that found nothing are looked for on their own at most.</summary>
    private const int MAX_NEAR_TERMS = 6;

    private const int MIN_LIKE_LENGTH = 3;

    /// <summary>How alike a word in a name and the word typed are at least, from 0 to 1, for one to count as the other misspelled.</summary>
    private const double MIN_LIKENESS = 0.35;

    /// <summary>How much a task counts that has the word typed with two neighbouring letters swapped, from 0 to 1.</summary>
    private const double SWAPPED_LIKENESS = 0.9;

    /// <summary>The ids of the tasks <see cref="Find" /> finds that <paramref name="request" /> shows, in order, and how many it finds in all.</summary>
    public async Task<FoundTasks> ReadAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> found = Find(request);
        if (await RareIdsAsync(request, cancellationToken) is { } rareIds)
            found = found.Where(task => rareIds.Contains(task.Id));

        List<long> shownIds = new();
        int total = 0;
        await foreach (long id in found.Select(task => task.Id).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (total >= request.Skip && shownIds.Count < request.Take)
                shownIds.Add(id);

            total++;
        }

        return new FoundTasks([.. shownIds], total);
    }

    /// <summary>The ids of the tasks nearest to what <paramref name="request" /> asks: those with at least half of its words or words like them, the most and most alike first.</summary>
    public async Task<FoundTasks> ReadNearestAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        SearchTerm[] terms = request.Terms.OrderByDescending(term => term.Variants[0].Length).Take(MAX_NEAR_TERMS).ToArray();
        List<KeyValuePair<long, double>> found = new();
        foreach (SearchTerm term in terms)
            found.AddRange(await ReadLikenessAsync(term, request, cancellationToken));

        long[] ids = found.GroupBy(task => task.Key, task => task.Value)
            .Where(task => task.Count() * 2 >= terms.Length)
            .OrderByDescending(task => task.Sum()).ThenByDescending(task => task.Key)
            .Select(task => task.Key).Take(request.Take).ToArray();
        return new FoundTasks(ids, ids.Length);
    }

    /// <summary>
    ///     The tasks the searcher of <paramref name="request" /> may read that pass its filter and have every one of its words, those with
    ///     the words in their name first, the newest first among each.
    /// </summary>
    public IOrderedQueryable<TaskItem> Find(SearchRequest request)
    {
        (ReadScope scope, IReadOnlyList<SearchTerm> terms) = (request.Scope, request.Terms);
        IQueryable<TaskItem> found = db.Tasks.Where(scope.Tasks);
        if (request.Passes is { } passes)
            found = found.Where(passes);

        foreach (SearchTerm term in terms)
        {
            IQueryable<long> ids = IdsOfTasksWith(term, scope);
            found = found.Where(task => ids.Contains(task.Id));
        }

        return terms.Count == 0
            ? found.OrderByDescending(task => task.Id)
            : found.OrderByDescending(SearchExtensions.MatchesAll<TaskItem>(task => task.NameSearchText, terms)).ThenByDescending(task => task.Id);
    }

    /// <summary>The ids of every task that has the first word of <paramref name="request" /> found in at most <see cref="RARE_LIMIT" /> places; null when it has no such word.</summary>
    private async Task<long[]?> RareIdsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        foreach (SearchTerm term in request.Terms)
        {
            long[] ids = await IdsOfTasksWith(term, request.Scope).Take(RARE_LIMIT + 1).ToArrayAsync(cancellationToken);
            if (ids.Length <= RARE_LIMIT)
                return ids;
        }

        return null;
    }

    /// <summary>The ids of the tasks that have <paramref name="term" /> in one of their texts <paramref name="scope" /> may read, once for each such text.</summary>
    private IQueryable<long> IdsOfTasksWith(SearchTerm term, ReadScope scope)
    {
        TaskTexts texts = new(db, scope);
        return texts.Within.Select(source => source.Texts).Prepend(texts.Own)
            .Select(source => source.Matching(text => text.SearchText, term).Select(text => text.TaskId))
            .Aggregate((all, one) => all.Concat(one));
    }

    /// <summary>The newest tasks that have <paramref name="term" />, each worth a whole word, those that have it with two neighbouring letters swapped, worth a little less, and those with a word like it in their name, worth how alike it is.</summary>
    private async Task<Dictionary<long, double>> ReadLikenessAsync(SearchTerm term, SearchRequest request, CancellationToken cancellationToken)
    {
        string typed = term.Variants[0];
        IQueryable<TaskItem> readable = db.Tasks.Where(request.Scope.Tasks).Where(request.Passes ?? (_ => true));
        Dictionary<long, double> likeness = (await ReadNewestAsync(term)).ToDictionary(id => id, _ => 1d);
        if (typed.Length < MIN_LIKE_LENGTH)
            return likeness;

        foreach (long id in term.Swapped() is { } swapped ? await ReadNewestAsync(swapped) : [])
            likeness.TryAdd(id, SWAPPED_LIKENESS);

        var alike = await readable.OrderByDescending(task => task.Id).Take(LIKE_LIMIT)
            .Select(task => new { task.Id, Likeness = EF.Functions.TrigramsWordSimilarity(SearchFunctions.Unaccent(typed), SearchFunctions.Unaccent(task.NameSearchText)) })
            .Where(task => task.Likeness >= MIN_LIKENESS)
            .OrderByDescending(task => task.Likeness).ThenByDescending(task => task.Id)
            .Take(RARE_LIMIT)
            .ToListAsync(cancellationToken);
        foreach (var task in alike)
            likeness.TryAdd(task.Id, task.Likeness);

        return likeness;

        Task<List<long>> ReadNewestAsync(SearchTerm wanted)
        {
            IQueryable<long> ids = IdsOfTasksWith(wanted, request.Scope);
            return readable.Where(task => ids.Contains(task.Id)).OrderByDescending(task => task.Id).Take(RARE_LIMIT).Select(task => task.Id).ToListAsync(cancellationToken);
        }
    }
}
