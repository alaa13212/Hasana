using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Comments;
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

        if (actions.Any(action => !action.IsComplete || (action is { Comment.Length: > 0, Roles: RuleRoles.None } && !CommentWords.Read(action.Comment, markdown, cancellationToken).IsSeen)))
            throw new RefusedException(Refusal.IncompleteRule);
    }

    public async Task RequireKnownAsync(RuleHolder holder, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        if (holder.IsPerson)
            return;

        long[] personIds = PeopleIn(effects);
        if (await db.People.CountAsync(person => personIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != personIds.Length)
            throw new RefusedException(Refusal.UnknownPerson);

        long[] teamIds = TeamsIn(effects);
        await db.RequireTeamsInUseAsync(teamIds, cancellationToken);

        long[] tagIds = TagsIn(effects);
        IQueryable<Project> own = await OwnProjectsAsync(holder, cancellationToken);
        if (await db.Tags.CountAsync(tag => tagIds.Contains(tag.Id) && tag.Listings.Any(listing => own.Any(project => project.Id == listing.ProjectId)), cancellationToken) != tagIds.Length)
            throw new RefusedException(Refusal.UnknownTag);

        await RequireFieldsAsync(own, effects, cancellationToken);
        long owningTeamId = holder.TeamId ?? await db.Projects.Where(project => project.Id == holder.ProjectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        await RequireProjectsAsync(owningTeamId, effects, cancellationToken);
        long[] assignedIds = AssignedIn(effects);
        if (holder.IsIntake && await SeatsIn(owningTeamId).CountAsync(seat => assignedIds.Contains(seat.PersonId), cancellationToken) != assignedIds.Length)
            throw new RefusedException(Refusal.AssigneeNotInTeam);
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
        List<FilterChoice> teams = await db.Teams.Where(team => teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        (long[] fieldIds, long[] tagIds, long[] projectIds) = (FieldsIn(effects), TagsIn(effects), ProjectsIn(effects));
        IQueryable<Project> readable = db.Projects.Where((await visibility.GetScopeAsync(cancellationToken)).Projects);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>().Where(field => fieldIds.Contains(field.Id) && readable.Any(project => project.Id == field.ProjectId)).ToListAsync(cancellationToken);
        List<TagSummary> tags = await db.Tags.Where(tag => tagIds.Contains(tag.Id) && tag.Listings.Any(listing => readable.Any(project => project.Id == listing.ProjectId)))
            .Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        IReadOnlyList<RuleProject> projects = await WithSectionsAsync(readable.Where(project => projectIds.Contains(project.Id)), cancellationToken);
        long[] kindIds = KindsIn(effects);
        List<DeliverableKind> kinds = kindIds.Length == 0 ? [] : await db.DeliverableKinds.AsNoTracking().Where(kind => kindIds.Contains(kind.Id)).ToListAsync(cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(comments, RuleCommentExcerpt.MAX_LENGTH, cancellationToken);
        return RuleChoices.From(new RuleNamesReadout(
            PersonSummary.ByName(people),
            teams,
            fields.Select(CustomFieldSummary.From).ToList(),
            tags,
            projects,
            kinds.Select(DeliverableKindSummary.From).ToList(),
            comments.Zip(excerpts, (comment, excerpt) => new RuleCommentExcerpt(comment, excerpt)).ToList()));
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

    public async Task<IReadOnlyList<RuleAssignee>> ReadMembersAsync(long teamId, long[]? personIds, CancellationToken cancellationToken)
    {
        if (personIds is { Length: 0 })
            return [];

        return await SeatsIn(teamId).Where(seat => personIds == null || personIds.Contains(seat.PersonId)).OrderBy(seat => seat.PersonId)
            .Select(seat => new RuleAssignee(seat.PersonId, seat.Team.Name, true)).ToListAsync(cancellationToken);
    }

    public async Task<bool> SeatAsync(Rule rule, IReadOnlyCollection<long> chosenIds, CancellationToken cancellationToken) =>
        (await ReadPlacesAsync(rule.Holder, AssignedIn(rule.Actions.Select(action => action.Effect)), cancellationToken)).Seat(rule, chosenIds);

    public async Task SeatNewAsync(long projectId, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken)
    {
        SeatPlaces places = await ReadPlacesAsync(RuleHolder.OfProject(projectId), AssignedIn(rules.SelectMany(rule => rule.Actions).Select(action => action.Effect)), cancellationToken);
        foreach (Rule rule in rules)
            places.Seat(rule, []);
    }

    /// <summary>The ids of the people <paramref name="effects" /> assign tasks to, each once.</summary>
    private static long[] AssignedIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => TasksIn(effect).Select(task => task.PersonId).Prepend(effect.PersonId)).OfType<long>().Distinct().ToArray();

    private static long[] PeopleIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => (effect.People?.Ids ?? []).Append(effect.PersonId ?? 0).Concat(TasksIn(effect).Select(task => task.PersonId ?? 0))
            .Concat(ApproversIn(effect).Select(approver => approver.PersonId ?? 0))).Where(id => id != 0).Distinct().ToArray();

    private static long[] TeamsIn(IEnumerable<RuleEffect> effects) =>
        effects.SelectMany(effect => TasksIn(effect).Select(task => task.TeamId).Concat(ApproversIn(effect).Select(approver => approver.TeamId)).Append(effect.TeamId)).OfType<long>().Distinct().ToArray();

    private static long[] FieldsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.FieldId).OfType<long>().Distinct().ToArray();

    private static long[] TagsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.TagId).OfType<long>().Distinct().ToArray();

    private static long[] ProjectsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.ProjectId).OfType<long>().Distinct().ToArray();

    private static string[] CommentsIn(IEnumerable<RuleEffect> effects) => effects.Select(effect => effect.Comment).OfType<string>().Distinct().ToArray();

    private static long[] KindsIn(IEnumerable<RuleEffect> effects) => effects.SelectMany(effect => effect.Expected?.Items ?? []).Select(item => item.KindId).OfType<long>().Distinct().ToArray();

    /// <summary>Who <paramref name="effect" /> names to approve Expected deliverables.</summary>
    private static IEnumerable<ExpectedApprover> ApproversIn(RuleEffect effect) => (effect.Expected?.Items ?? []).Select(item => item.Approver).OfType<ExpectedApprover>();

    private static IReadOnlyList<RuleNewTask> TasksIn(RuleEffect effect) => effect.NewTasks?.Tasks ?? [];

    /// <summary>The projects whose Custom fields and Tags a Rule of <paramref name="holder" /> may name: its own, or for an Intake every one the caller may read.</summary>
    private async Task<IQueryable<Project>> OwnProjectsAsync(RuleHolder holder, CancellationToken cancellationToken) =>
        holder.ProjectId is { } projectId ? db.Projects.Where(project => project.Id == projectId) : db.Projects.Where((await visibility.GetScopeAsync(cancellationToken)).Projects);

    /// <summary>Reads where a Rule of <paramref name="holder" /> can put the people with <paramref name="personIds" />; nothing for nobody.</summary>
    private async Task<SeatPlaces> ReadPlacesAsync(RuleHolder holder, long[] personIds, CancellationToken cancellationToken)
    {
        if (personIds.Length == 0)
            return new SeatPlaces(Enumerable.Empty<TeamMembership>().ToLookup(seat => seat.PersonId, seat => seat.TeamId));

        IQueryable<TeamMembership> places = holder.TeamId is { } teamId
            ? SeatsIn(teamId)
            : SeatsFor(await db.Projects.Where(project => project.Id == holder.ProjectId).Select(project => project.TeamId).SingleAsync(cancellationToken));
        List<TeamMembership> seats = await places.Where(seat => personIds.Contains(seat.PersonId)).AsNoTracking().ToListAsync(cancellationToken);
        return new SeatPlaces(seats.ToLookup(seat => seat.PersonId, seat => seat.TeamId));
    }

    /// <summary>The places of active people in teams but as Guests, each person's first the one a task of the team with <paramref name="owningTeamId" /> goes to.</summary>
    private IQueryable<TeamMembership> SeatsFor(long owningTeamId) =>
        db.TeamMemberships.Assignable().InPlacingOrder(owningTeamId);

    /// <summary>The places of active people in the team with <paramref name="teamId" /> but as Guests.</summary>
    private IQueryable<TeamMembership> SeatsIn(long teamId) => db.TeamMemberships.Assignable().Where(seat => seat.TeamId == teamId);

    /// <summary>The <paramref name="projects" /> by name, each with its sections in their order.</summary>
    private async Task<IReadOnlyList<RuleProject>> WithSectionsAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        List<FilterChoice> named = await projects.OrderBy(project => project.Name).ThenBy(project => project.Id).Select(FilterChoice.FromItem<Project>()).ToListAsync(cancellationToken);
        ILookup<long, Section> sections = (await db.Sections.AsNoTracking().Where(section => projects.Any(project => project.Id == section.ProjectId))
            .OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken)).ToLookup(section => section.ProjectId);
        return named.Select(project => RuleProject.From(project, sections[project.Id])).ToList();
    }

    /// <summary>Refuses unless each field <paramref name="effects" /> name is on the list of one of the projects <paramref name="own" /> and takes the value it is set to.</summary>
    private async Task RequireFieldsAsync(IQueryable<Project> own, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] fieldIds = FieldsIn(effects);
        Dictionary<long, CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options)
            .Where(field => own.Any(project => project.Id == field.ProjectId) && !field.IsOffList && fieldIds.Contains(field.Id)).ToDictionaryAsync(field => field.Id, cancellationToken);
        foreach (RuleEffect effect in effects.Where(effect => effect.FieldId is not null))
        {
            CustomField field = fields.GetValueOrDefault(effect.FieldId!.Value) ?? throw new RefusedException(Refusal.UnknownField);
            if (effect.Value is { } value)
                field.RequireFit(value);
        }
    }

    /// <summary>Refuses unless each project <paramref name="effects" /> name is one the caller may read, of the team with <paramref name="owningTeamId" />, and has the section named with it.</summary>
    private async Task RequireProjectsAsync(long owningTeamId, IReadOnlyCollection<RuleEffect> effects, CancellationToken cancellationToken)
    {
        if (ProjectsIn(effects) is not { Length: > 0 } namedIds)
            return;

        Dictionary<long, RuleProject> readable = (await ReadNamesAsync(effects, cancellationToken)).Projects.ToDictionary(project => project.Id);
        if (namedIds.Any(id => !readable.ContainsKey(id)))
            throw new RefusedException(Refusal.UnknownProject);

        if (await db.Projects.AnyAsync(project => namedIds.Contains(project.Id) && project.TeamId != owningTeamId, cancellationToken))
            throw new RefusedException(Refusal.RuleProjectOfOtherTeam);

        if (effects.Any(effect => effect is { ProjectId: { } id, SectionId: { } sectionId } && readable[id].Sections.All(section => section.Id != sectionId)))
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>The ids of the teams each person can be assigned in from a project, the one a task goes to first.</summary>
    private readonly record struct SeatPlaces(ILookup<long, long> TeamsOf)
    {
        /// <summary>Seats everyone <paramref name="rule" /> assigns tasks to as <see cref="IRuleActionParts.SeatAsync" /> says, those with <paramref name="chosenIds" /> anew.</summary>
        public bool Seat(Rule rule, IReadOnlyCollection<long> chosenIds)
        {
            long[] assignedIds = AssignedIn(rule.Actions.Select(action => action.Effect));
            bool isChanged = rule.Seats.RemoveAll(seat => !assignedIds.Contains(seat.PersonId)) > 0;
            foreach (long personId in assignedIds)
            {
                List<long> teamIds = TeamsOf[personId].ToList();
                RuleSeat? kept = rule.Seats.Find(seat => seat.PersonId == personId);
                if (kept is not null && (teamIds.Count == 0 || !chosenIds.Contains(personId)))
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
