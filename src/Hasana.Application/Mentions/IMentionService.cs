using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Mentions;

[RemoteService]
public interface IMentionService
{
    /// <summary>
    ///     What the caller may mention that fits the form, at most <see cref="MentionSuggestForm.MAX_COUNT" />, best match first and closed tasks last; without words, the
    ///     people on its task, then what the caller's comments mentioned last. Leaves out what the caller may not read, deactivated people and archived projects.
    ///     Refuses with <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(MentionSuggestForm form, CancellationToken cancellationToken);

    /// <summary>The person, task, team, project or portfolio of <paramref name="query" />, if the caller may read it.</summary>
    Task<FoundMention> FindAsync(MentionQuery query, CancellationToken cancellationToken);
}
