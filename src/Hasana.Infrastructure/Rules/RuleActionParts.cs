using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleActionParts(HasanaDbContext db, IVisibility visibility, IRichText richText, IMarkdownText markdown) : IRuleActionParts
{
    public void StoreComments(IReadOnlyCollection<RuleActionForm> actions, CancellationToken cancellationToken)
    {
        foreach (RuleActionForm action in actions.Where(action => action.Comment.Length > 0))
            action.Comment = TextLimit.OF_RULE_COMMENT.Store(action.Comment, markdown, cancellationToken).Value;

        if (actions.Any(action => !action.IsComplete))
            throw new RefusedException(Refusal.IncompleteRule);
    }

    public async Task RequireKnownAsync(long projectId, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] personIds = PeopleIn(effects);
        if (await db.People.CountAsync(person => personIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != personIds.Length)
            throw new RefusedException(Refusal.UnknownPerson);

        long[] teamIds = TeamsIn(effects);
        if (await db.Teams.CountAsync(team => teamIds.Contains(team.Id), cancellationToken) != teamIds.Length)
            throw new RefusedException(Refusal.UnknownTeam);

        long[] tagIds = TagsIn(effects);
        if (await db.ProjectTags.CountAsync(listing => listing.ProjectId == projectId && tagIds.Contains(listing.TagId), cancellationToken) != tagIds.Length)
            throw new RefusedException(Refusal.UnknownTag);

        await RequireFieldsAsync(projectId, effects, cancellationToken);
        await RequireProjectsAsync(projectId, effects, cancellationToken);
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
        (long[] fieldIds, long[] tagIds, long[] projectIds) = (FieldsIn(effects), TagsIn(effects), ProjectsIn(effects));
        IQueryable<Project> readable = db.Projects.Where((await visibility.GetScopeAsync(cancellationToken)).Projects);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>().Where(field => fieldIds.Contains(field.Id)).ToListAsync(cancellationToken);
        List<TagSummary> tags = await db.Tags.Where(tag => tagIds.Contains(tag.Id) && tag.Listings.Any(listing => readable.Any(project => project.Id == listing.ProjectId)))
            .Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        IReadOnlyList<RuleProject> projects = await WithSectionsAsync(readable.Where(project => projectIds.Contains(project.Id)), cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(comments, RuleCommentExcerpt.MAX_LENGTH, cancellationToken);
        return RuleChoices.NONE with
        {
            People = PersonSummary.ByName(people),
            Teams = teams,
            Fields = fields.Select(CustomFieldSummary.From).ToList(),
            Tags = tags,
            Projects = projects,
            Comments = comments.Zip(excerpts, (comment, excerpt) => new RuleCommentExcerpt(comment, excerpt)).ToList(),
        };
    }

    public async Task<IReadOnlyList<RuleProject>> ReadProjectsAsync(long owningTeamId, CancellationToken cancellationToken)
    {
        IQueryable<Project> readable = db.Projects.Where((await visibility.GetScopeAsync(cancellationToken)).Projects);
        return await WithSectionsAsync(readable.Where(Project.IsActive).Where(project => project.TeamId == owningTeamId), cancellationToken);
    }

    public async Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(long owningTeamId, long[]? personIds, CancellationToken cancellationToken)
    {
        if (personIds is { Length: 0 })
            return [];

        List<TeamMembership> seats = await SeatsFor(owningTeamId).Where(seat => personIds == null || personIds.Contains(seat.PersonId)).Include(seat => seat.Team).AsNoTracking().ToListAsync(cancellationToken);
        return seats.DistinctBy(seat => seat.PersonId).Select(seat => new RuleAssignee(seat.PersonId, seat.Team.Name, seat.TeamId == owningTeamId && !seat.Team.IsLeadOnly)).ToList();
    }

    public async Task<bool> SeatAsync(Rule rule, IReadOnlyCollection<RuleEffect> changed, CancellationToken cancellationToken) =>
        (await ReadPlacesAsync(rule.ProjectId, AssignedIn(rule.Actions.Select(action => action.Effect)), cancellationToken)).Seat(rule, AssignedIn(changed));

    public async Task SeatNewAsync(long projectId, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken)
    {
        SeatPlaces places = await ReadPlacesAsync(projectId, AssignedIn(rules.SelectMany(rule => rule.Actions).Select(action => action.Effect)), cancellationToken);
        foreach (Rule rule in rules)
            places.Seat(rule, AssignedIn(rule.Actions.Select(action => action.Effect)));
    }

    /// <summary>The ids of the people <paramref name="effects" /> assign tasks to, each once.</summary>
    private static long[] AssignedIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => TasksIn(effect).Select(task => task.PersonId).Prepend(effect.PersonId)).OfType<long>().Distinct().ToArray();

    private static long[] PeopleIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => (effect.People?.Ids ?? []).Append(effect.PersonId ?? 0).Concat(TasksIn(effect).Select(task => task.PersonId ?? 0))).Where(id => id != 0).Distinct().ToArray();

    private static long[] TeamsIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => TasksIn(effect).Select(task => task.TeamId).Append(effect.TeamId)).OfType<long>().Distinct().ToArray();

    private static long[] FieldsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.FieldId).OfType<long>().Distinct().ToArray();

    private static long[] TagsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.TagId).OfType<long>().Distinct().ToArray();

    private static long[] ProjectsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.ProjectId).OfType<long>().Distinct().ToArray();

    private static string[] CommentsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.Comment).OfType<string>().Distinct().ToArray();

    private static IReadOnlyList<RuleNewTask> TasksIn(RuleEffect effect) => effect.NewTasks?.Tasks ?? [];

    /// <summary>Reads where a Rule of the project with <paramref name="projectId" /> can put the people with <paramref name="personIds" />; nothing for nobody.</summary>
    private async Task<SeatPlaces> ReadPlacesAsync(long projectId, long[] personIds, CancellationToken cancellationToken)
    {
        if (personIds.Length == 0)
            return new SeatPlaces(0, Enumerable.Empty<TeamMembership>().ToLookup(seat => seat.PersonId, seat => seat.TeamId));

        long owningTeamId = await db.Projects.Where(project => project.Id == projectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        List<TeamMembership> seats = await SeatsFor(owningTeamId).Where(seat => personIds.Contains(seat.PersonId)).AsNoTracking().ToListAsync(cancellationToken);
        return new SeatPlaces(owningTeamId, seats.ToLookup(seat => seat.PersonId, seat => seat.TeamId));
    }

    /// <summary>The places of active people in teams but as Guests, each person's first the one a task of the team with <paramref name="owningTeamId" /> goes to.</summary>
    private IQueryable<TeamMembership> SeatsFor(long owningTeamId) =>
        db.TeamMemberships.Where(seat => seat.Role != TeamRole.Guest && seat.Person.DeactivatedAt == null).InPlacingOrder(owningTeamId);

    /// <summary>The <paramref name="projects" /> by name, each with its sections in their order.</summary>
    private async Task<IReadOnlyList<RuleProject>> WithSectionsAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        List<FilterChoice> named = await projects.OrderBy(project => project.Name).ThenBy(project => project.Id).Select(FilterChoice.FromItem<Project>()).ToListAsync(cancellationToken);
        ILookup<long, Section> sections = (await db.Sections.AsNoTracking().Where(section => projects.Any(project => project.Id == section.ProjectId))
            .OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken)).ToLookup(section => section.ProjectId);
        return named.Select(project => RuleProject.From(project, sections[project.Id])).ToList();
    }

    /// <summary>Refuses unless each field <paramref name="effects" /> name is on the list of the project with <paramref name="projectId" /> and takes the value it is set to.</summary>
    private async Task RequireFieldsAsync(long projectId, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] fieldIds = FieldsIn(effects);
        Dictionary<long, CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options)
            .Where(field => field.ProjectId == projectId && !field.IsOffList && fieldIds.Contains(field.Id)).ToDictionaryAsync(field => field.Id, cancellationToken);
        foreach (RuleEffect effect in effects.Where(effect => effect.FieldId is not null))
        {
            CustomField field = fields.GetValueOrDefault(effect.FieldId!.Value) ?? throw new RefusedException(Refusal.UnknownField);
            if (effect.Value is { } value)
                field.Accept(new SetFieldValueForm { Text = value.Text ?? string.Empty, Number = value.Number, OptionId = value.OptionId });
        }
    }

    /// <summary>Refuses unless each project <paramref name="effects" /> name is one the caller may read, of the team that owns the project with <paramref name="projectId" />, and has the section named with it.</summary>
    private async Task RequireProjectsAsync(long projectId, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        if (ProjectsIn(effects) is not { Length: > 0 } namedIds)
            return;

        Dictionary<long, RuleProject> readable = (await ReadNamesAsync(effects, cancellationToken)).Projects.ToDictionary(project => project.Id);
        if (namedIds.Any(id => !readable.ContainsKey(id)))
            throw new RefusedException(Refusal.UnknownProject);

        if (await db.Projects.AnyAsync(project => namedIds.Contains(project.Id) && !db.Projects.Any(own => own.Id == projectId && own.TeamId == project.TeamId), cancellationToken))
            throw new RefusedException(Refusal.RuleProjectOfOtherTeam);

        if (effects.Any(effect => effect is { ProjectId: { } id, SectionId: { } sectionId } && readable[id].Sections.All(section => section.Id != sectionId)))
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>The id of the team that owns a project, and the ids of the teams each person can be assigned in there, the one a task goes to first.</summary>
    private readonly record struct SeatPlaces(long OwningTeamId, ILookup<long, long> TeamsOf)
    {
        /// <summary>Seats everyone <paramref name="rule" /> assigns tasks to as <see cref="IRuleActionParts.SeatAsync" /> says, those with <paramref name="changedIds" /> anew.</summary>
        public bool Seat(Rule rule, long[] changedIds)
        {
            long[] assignedIds = AssignedIn(rule.Actions.Select(action => action.Effect));
            bool isChanged = rule.Seats.RemoveAll(seat => !assignedIds.Contains(seat.PersonId)) > 0;
            foreach (long personId in assignedIds)
            {
                List<long> teamIds = TeamsOf[personId].ToList();
                RuleSeat? kept = rule.Seats.Find(seat => seat.PersonId == personId);
                if (kept is not null && !changedIds.Contains(personId) && (teamIds.Count == 0 || kept.IsHeldIn(teamIds, OwningTeamId)))
                    continue;

                long? teamId = teamIds.Count > 0 ? teamIds[0] : null;
                isChanged |= kept is null || kept.TeamId != teamId;
                if (kept is null)
                    rule.Seats.Add(kept = new RuleSeat { PersonId = personId });

                kept.TeamId = teamId;
            }

            return isChanged;
        }
    }
}
