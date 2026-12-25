using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Checks and reads what the actions of Rules name.</summary>
internal interface IRuleActionParts
{
    /// <summary>Turns the comments of <paramref name="actions" /> into the Markdown they are stored as; refuses one that is too long with <see cref="Refusal.RuleCommentTooLong" /> and one left empty as incomplete.</summary>
    void StoreComments(IReadOnlyCollection<RuleActionForm> actions, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses unless a Rule of the project with <paramref name="projectId" /> may name all that <paramref name="effects" /> do: active people, teams that are there, its Custom fields
    ///     with values of their kind, the Tags it lists, and projects of its team that the caller may read, with their sections.
    /// </summary>
    Task RequireKnownAsync(long projectId, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The stored comments of <paramref name="effects" />, each with what it mentions named for the reader.</summary>
    Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>What <paramref name="effects" /> name but the sections of their own project, without the Tags and projects the caller may not know, and the start of each of their comments.</summary>
    Task<RuleChoices> ReadNamesAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The active projects of the team with <paramref name="owningTeamId" /> that the caller may read, by name.</summary>
    Task<IReadOnlyList<RuleProject>> ReadProjectsAsync(long owningTeamId, CancellationToken cancellationToken);

    /// <summary>Where a Rule of a project of the team with <paramref name="owningTeamId" /> puts the tasks it assigns to each of <paramref name="personIds" />, or to anyone for null; nobody a task cannot go to.</summary>
    Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(long owningTeamId, long[]? personIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps in which team <paramref name="rule" /> assigns tasks to each person its actions name: a person whom one of <paramref name="changed" /> names anew
    ///     where they are now, one who left the team they were assigned in where they are now if anywhere, and others as before. True when that changed where someone is assigned.
    /// </summary>
    Task<bool> SeatAsync(Rule rule, IReadOnlyCollection<RuleEffect> changed, CancellationToken cancellationToken);

    /// <summary>As <see cref="SeatAsync" />, for the new <paramref name="rules" /> of the project with <paramref name="projectId" /> at once.</summary>
    Task SeatNewAsync(long projectId, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken);
}
