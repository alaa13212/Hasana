using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Checks and reads what the actions of Rules name.</summary>
internal interface IRuleActionParts
{
    /// <summary>Turns the comments of <paramref name="actions" /> into the Markdown they are stored as; refuses one that is too long with <see cref="Refusal.RuleCommentTooLong" /> and one left empty, or that shows nothing and mentions no roles, as incomplete.</summary>
    void StoreComments(IReadOnlyCollection<RuleActionForm> actions, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses unless a Rule of <paramref name="holder" /> may name all that <paramref name="effects" /> do: active people, teams that are there, the project's Custom fields with values of their
    ///     kind and the Tags it lists, and projects of its team that the caller may read, with their sections. For an Intake the fields and Tags are those of any project the caller
    ///     may read, and it assigns to people of its team. The Rules of a person name nothing here: their sections are checked on their own.
    /// </summary>
    Task RequireKnownAsync(RuleHolder holder, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The stored comments of <paramref name="effects" />, each with what it mentions named for the reader.</summary>
    Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>What <paramref name="effects" /> name but the sections of their own project, without the Custom fields, Tags and projects the caller may not know, and the start of each of their comments.</summary>
    Task<RuleChoices> ReadNamesAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken);

    /// <summary>The active projects of the team with <paramref name="owningTeamId" /> that the caller may read, by name.</summary>
    Task<IReadOnlyList<RuleProject>> ReadProjectsAsync(long owningTeamId, CancellationToken cancellationToken);

    /// <summary>Where a Rule of a project of the team with <paramref name="owningTeamId" /> puts the tasks it assigns to each of <paramref name="personIds" />, or to anyone for null; nobody a task cannot go to.</summary>
    Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(long owningTeamId, long[]? personIds, CancellationToken cancellationToken);

    /// <summary>The people a Rule of the Intake of the team with <paramref name="teamId" /> can assign tasks to, of those with <paramref name="personIds" /> or of everyone for null.</summary>
    Task<IReadOnlyList<RuleAssignee>> ReadMembersAsync(long teamId, long[]? personIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps in which team <paramref name="rule" /> assigns tasks to each person its actions name: one it did not assign to before and one
    ///     of <paramref name="chosenIds" /> where they are now, and others as before, also when they left that team. True when that changed where someone is assigned.
    /// </summary>
    Task<bool> SeatAsync(Rule rule, IReadOnlyCollection<long> chosenIds, CancellationToken cancellationToken);

    /// <summary>As <see cref="SeatAsync" />, for the new <paramref name="rules" /> of the project with <paramref name="projectId" /> at once.</summary>
    Task SeatNewAsync(long projectId, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken);
}
