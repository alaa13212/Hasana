using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface IRelatedTaskService
{
    /// <summary>
    ///     Relates two tasks, shown on both, for whoever may change either and read the other; relating tasks that are related changes nothing.
    ///     Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.RelatedTaskChangeNotAllowed" />, <see cref="Refusal.RelatedToOwnSubtask" /> or <see cref="Refusal.RelatedLimitReached" />.
    /// </summary>
    Task RelateAsync(RelateTaskForm form, CancellationToken cancellationToken);

    /// <summary>Takes the relation of two tasks away, for whoever may change either and read the one it is taken from; tasks that are not related change nothing. Refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.RelatedTaskChangeNotAllowed" />.</summary>
    Task UnrelateAsync(RelateTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     At most <see cref="RelatableQuery.MAX_COUNT" /> tasks the caller may read whose name has the typed words, in name order, that the task of the query may be related to:
    ///     not itself, its parent or its subtasks, nor one it is related to already. Refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    Task<IReadOnlyList<SearchSuggestion>> FindRelatableAsync(RelatableQuery query, CancellationToken cancellationToken);
}
