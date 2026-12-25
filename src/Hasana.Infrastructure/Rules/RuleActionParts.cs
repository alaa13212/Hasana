using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleActionParts(HasanaDbContext db, IRichText richText, IMarkdownText markdown) : IRuleActionParts
{
    public void StoreComments(IReadOnlyCollection<RuleActionForm> actions, CancellationToken cancellationToken)
    {
        foreach (RuleActionForm action in actions.Where(action => action.Comment.Length > 0))
            action.Comment = TextLimit.OF_RULE_COMMENT.Store(action.Comment, markdown, cancellationToken).Value;

        if (actions.Any(action => !action.IsComplete))
            throw new RefusedException(Refusal.IncompleteRule);
    }

    public async Task RequireKnownAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] personIds = PeopleIn(effects);
        if (await db.People.CountAsync(person => personIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != personIds.Length)
            throw new RefusedException(Refusal.UnknownPerson);

        long[] teamIds = TeamsIn(effects);
        if (await db.Teams.CountAsync(team => teamIds.Contains(team.Id), cancellationToken) != teamIds.Length)
            throw new RefusedException(Refusal.UnknownTeam);
    }

    public async Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleEffect> effects, CancellationToken cancellationToken)
    {
        string[] comments = CommentsIn(effects);
        IReadOnlyList<ShownText> shown = await richText.ShowAllAsync(comments, canEdit: true, cancellationToken);
        return comments.Zip(shown).ToDictionary(pair => pair.First, pair => pair.Second.Markdown);
    }

    public async Task<RuleChoices> ReadNamesAsync(IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        (long[] personIds, long[] teamIds, string[] comments) = (PeopleIn(effects), TeamsIn(effects), CommentsIn(effects));
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.Where(team => teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FromItem<Team>()).ToListAsync(cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(comments, RuleCommentExcerpt.MAX_LENGTH, cancellationToken);
        return RuleChoices.NONE with
        {
            People = PersonSummary.ByName(people),
            Teams = teams,
            Comments = comments.Zip(excerpts, (comment, excerpt) => new RuleCommentExcerpt(comment, excerpt)).ToList(),
        };
    }

    public async Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(long projectId, long[]? personIds, CancellationToken cancellationToken)
    {
        if (personIds is { Length: 0 })
            return [];

        long owningTeamId = await db.Projects.Where(project => project.Id == projectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        var seats = await db.TeamMemberships.Where(seat => seat.Role != TeamRole.Guest && seat.Person.DeactivatedAt == null && (personIds == null || personIds.Contains(seat.PersonId)))
            .InPlacingOrder(owningTeamId).Select(seat => new { seat.PersonId, seat.TeamId, seat.Team.Name, seat.Team.IsLeadOnly }).ToListAsync(cancellationToken);
        return seats.DistinctBy(seat => seat.PersonId).Select(seat => new RuleAssignee(seat.PersonId, seat.Name, seat.TeamId == owningTeamId && !seat.IsLeadOnly)).ToList();
    }

    private static long[] PeopleIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => effect.PersonId is { } personId ? [personId] : effect.People?.Ids ?? []).Distinct().ToArray();

    private static long[] TeamsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.TeamId).OfType<long>().Distinct().ToArray();

    private static string[] CommentsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.Comment).OfType<string>().Distinct().ToArray();
}
