using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Checks and reads the people, teams and comments that actions of Rules name.</summary>
internal interface IRuleActionParts
{
    /// <summary>Turns the comments of <paramref name="actions" /> into the Markdown they are stored as; refuses one that is too long with <see cref="Refusal.RuleCommentTooLong" /> and one left empty as incomplete.</summary>
    void StoreComments(IReadOnlyCollection<RuleActionForm> actions, CancellationToken cancellationToken);

    /// <summary>Refuses unless everyone <paramref name="effects" /> name is active and every team is there.</summary>
    Task RequireKnownAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The stored comments of <paramref name="effects" />, each with what it mentions named for the reader.</summary>
    Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The names of the people and teams <paramref name="effects" /> name, and the start of each of their comments.</summary>
    Task<RuleChoices> ReadNamesAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>Where a Rule of the project with <paramref name="projectId" /> puts the tasks it assigns to each of <paramref name="personIds" />, or to anyone for null; nobody a task cannot go to.</summary>
    Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(long projectId, long[]? personIds, CancellationToken cancellationToken);
}
