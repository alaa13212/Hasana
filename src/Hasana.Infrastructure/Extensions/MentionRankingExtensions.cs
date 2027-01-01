using Hasana.Domain.Search;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds items by the start of their names.</summary>
internal static class MentionRankingExtensions
{
    private const string ANY_TEXT = "%";

    /// <summary>The one of <paramref name="tasks" /> whose number the <paramref name="words" /> name, and those that have every one of them, with how well they match.</summary>
    public static IQueryable<RankedCandidate<MentionCandidate>> RankTasks(this IQueryable<MentionCandidate> tasks, MentionWords words) =>
        words.Number is { } number
            ? tasks.Where(task => task.Id == number).Select(task => new RankedCandidate<MentionCandidate> { Item = task, Match = NameMatch.Number })
                .Concat(tasks.Where(task => task.Id != number).Rank(words))
            : tasks.Rank(words);

    /// <summary>Those of <paramref name="items" /> that have every one of <paramref name="words" />, with how well they match.</summary>
    public static IQueryable<RankedCandidate<T>> Rank<T>(this IQueryable<T> items, MentionWords words) where T : NamedCandidate
    {
        string typed = words.Typed;
        string folded = words.Folded;
        string start = string.Join(' ', words.Terms.Select(term => term.Variants[0])) + ANY_TEXT;
        string laterStart = $"{ANY_TEXT} {start}";
        return items.MatchingAll(item => item.SearchText, words.Terms).Select(item => new RankedCandidate<T>
        {
            Item = item,
            Match = SearchFunctions.Unaccent(item.Name).ToLower() == SearchFunctions.Unaccent(typed).ToLower() || SearchFunctions.Unaccent(item.SearchText) == SearchFunctions.Unaccent(folded) ? NameMatch.Whole
                : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(start)) ? NameMatch.Start
                : EF.Functions.ILike(SearchFunctions.Unaccent(item.SearchText), SearchFunctions.Unaccent(laterStart)) ? NameMatch.Word
                : NameMatch.Part,
        });
    }
}
