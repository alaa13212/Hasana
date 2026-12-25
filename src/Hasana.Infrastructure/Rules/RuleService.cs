using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Search;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IProjectActivityLog activity,
    IVisibility visibility,
    IRuleConditions conditions,
    IStaleConditions stale,
    IRuleRunReader runs,
    IRuleActionParts parts,
    IRuleFaults faults,
    ISearchNamer namer,
    ICurrentSession session,
    TimeProvider clock) : IRuleService
{
    public async Task<ProjectRules> GetRulesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        List<Rule> rules = await InOrder(projectId).AsNoTracking().Include(rule => rule.SavedBy).ToListAsync(cancellationToken);
        bool canChange = await CanChangeAsync(project, cancellationToken);
        IReadOnlyList<RuleView> views = await ViewsOfAsync(projectId, rules, cancellationToken);
        RuleChoices choices = await ReadChoicesAsync(ChoicesWanted.By(projectId, views), cancellationToken);
        FilterGroup named = new() { Groups = views.Select(rule => rule.Conditions).OfType<FilterGroup>().ToList() };
        SearchNames names = await namer.NameAsync(new SearchNameForm { Where = named }, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        return ProjectRules.From(project, new ProjectRulesReadout(canChange, choices, views, names));
    }

    public async Task<RuleChoices> GetRuleChoicesAsync(long projectId, long? ruleId, CancellationToken cancellationToken)
    {
        await RequireChangeAsync(projectId, cancellationToken);
        List<Rule> named = await InOrder(projectId).AsNoTracking().Where(rule => rule.Id == ruleId).ToListAsync(cancellationToken);
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(EffectsOf(named), cancellationToken);
        List<RuleView> views = named.Select(rule => RuleView.From(rule, new RuleReadout(null, null) { NamedComments = comments })).ToList();
        return await ReadChoicesAsync(ChoicesWanted.By(projectId, views) with { ShouldOffer = true }, cancellationToken);
    }

    public async Task<SavedRule> SaveRuleAsync(RuleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        parts.StoreComments(form.Actions, cancellationToken);
        List<RuleEffect> effects = form.Actions.Select(action => action.ToEffect()!.Value).ToList();
        Rule? saved = null;
        await ChangeRulesAsync(form.ProjectId, async rules =>
        {
            await conditions.FollowAsync(form.Conditions, form.ProjectId, cancellationToken);
            RuleTrigger trigger = form.Trigger.ToTrigger()!.Value;
            if (form.RuleId is { } ruleId)
            {
                saved = rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule);
                RuleView view = RuleView.From(saved);
                await stale.MarkAsync(view.Conditions, new ThingBounds(null, form.ProjectId), cancellationToken);
                if (form.IsAsSaved(view) && !await parts.SeatAsync(saved, form.ChosenPersonIds(), cancellationToken))
                    return;

                if (form.Version != saved.Version)
                    throw new RefusedException(Refusal.RuleSavedMeanwhile);

                if (trigger != saved.Trigger)
                    await RequireKnownAsync(form.ProjectId, trigger, cancellationToken);

                List<RuleEffect> changed = effects.Except(view.Actions).ToList();
                RequireNoRolesBut(view.Actions, changed);
                await RequireSectionsAsync(form.ProjectId, changed, cancellationToken);
                await parts.RequireKnownAsync(form.ProjectId, changed, cancellationToken);
                if (!RuleFilter.IsSame(form.Conditions, view.Conditions))
                    await conditions.RequireKnownAsync(WantedBy(form), cancellationToken);

                Write(form, saved);
                await parts.SeatAsync(saved, form.ChosenPersonIds(), cancellationToken);
                saved.KeepNamed(RuleUses.ThingsOf(saved, cancellationToken));
                await RecoverAsync(saved, cancellationToken);
                Record(saved, ProjectActivityKind.RuleChanged);
                return;
            }

            if (rules.Count >= Rule.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyRules);

            await RequireKnownAsync(form.ProjectId, trigger, cancellationToken);
            RequireNoRolesBut([], effects);
            await RequireSectionsAsync(form.ProjectId, effects, cancellationToken);
            await parts.RequireKnownAsync(form.ProjectId, effects, cancellationToken);
            await conditions.RequireKnownAsync(WantedBy(form), cancellationToken);
            saved = new Rule { ProjectId = form.ProjectId, Position = rules.Count + 1 };
            saved.SwitchOn(clock.GetUtcNow());
            Write(form, saved);
            await parts.SeatAsync(saved, [], cancellationToken);
            saved.KeepNamed(RuleUses.ThingsOf(saved, cancellationToken));
            db.Rules.Add(saved);
            Record(saved, ProjectActivityKind.RuleMade);
        }, cancellationToken);
        return SavedRule.From(saved!);
    }

    public async Task<RuleMatches> CountMatchesAsync(RuleMatchForm form, CancellationToken cancellationToken)
    {
        await RequireChangeAsync(form.ProjectId, cancellationToken);
        return new RuleMatches(await conditions.CountOpenAsync(new ConditionsWanted(form.ProjectId, form.Conditions, form.CanRunOnSubtasks), cancellationToken));
    }

    public async Task<RuleRunList> GetRunsAsync(RuleRunsQuery query, CancellationToken cancellationToken)
    {
        long projectId = await RequireProjectOfAsync(query.RuleId, cancellationToken);
        await projects.RequireReadAsync(projectId, cancellationToken).RefuseUnknownProjectAsAsync(Refusal.UnknownRule);
        return await runs.ReadAsync(query, cancellationToken);
    }

    public async Task<long> DuplicateRuleAsync(DuplicateRuleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Rule? copy = null;
        await ChangeRuleAsync(form.RuleId, (rules, rule) =>
        {
            if (rules.Count >= Rule.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyRules);

            DateTimeOffset now = clock.GetUtcNow();
            copy = rule.Copy(form.Name.Trim(), now);
            copy.MarkSaved(session.RequirePersonId(), now);
            rules.Insert(rules.IndexOf(rule) + 1, copy);
            PositionedList.Number(rules);
            db.Rules.Add(copy);
            Record(copy, ProjectActivityKind.RuleMade);
            return Task.CompletedTask;
        }, cancellationToken);
        return copy!.Id;
    }

    public Task SetOnAsync(RuleSwitchForm form, CancellationToken cancellationToken) =>
        ChangeRuleAsync(form.RuleId, (_, rule) =>
        {
            if (rule.IsOn == form.IsOn)
                return Task.CompletedTask;

            if (form.IsOn)
                rule.SwitchOn(clock.GetUtcNow());
            else
                rule.SwitchOff();

            Record(rule, form.IsOn ? ProjectActivityKind.RuleSwitchedOn : ProjectActivityKind.RuleSwitchedOff);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task MoveRuleAsync(MoveRuleForm form, CancellationToken cancellationToken) =>
        ChangeRuleAsync(form.RuleId, (rules, rule) =>
        {
            rules.Move(rule, form.Places);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken) =>
        ChangeRuleAsync(ruleId, async (rules, rule) =>
        {
            await db.RuleDateCauses.Where(cause => cause.RuleId == ruleId).ExecuteDeleteAsync(cancellationToken);
            await db.RuleDateRuns.Where(run => run.RuleId == ruleId).ExecuteDeleteAsync(cancellationToken);
            await db.RuleRuns.Where(run => run.RuleId == ruleId).ExecuteDeleteAsync(cancellationToken);
            rules.Remove(rule);
            PositionedList.Number(rules);
            db.RuleActions.RemoveRange(rule.Actions);
            rule.Remove(clock.GetUtcNow());
            Record(rule, ProjectActivityKind.RuleDeleted);
        }, cancellationToken);

    private static IEnumerable<RuleEffect> EffectsOf(IEnumerable<Rule> rules) => rules.SelectMany(rule => rule.Actions).Select(action => action.Effect);

    /// <summary>Refuses unless each Template role <paramref name="effects" /> name is one the Rule came with, among <paramref name="held" />: a project has none to choose.</summary>
    private static void RequireNoRolesBut(IEnumerable<RuleEffect> held, IEnumerable<RuleEffect> effects)
    {
        if (effects.SelectMany(effect => effect.RoleIds).Except(held.SelectMany(effect => effect.RoleIds)).Any())
            throw new RefusedException(Refusal.UnknownTemplateRole);
    }

    private static ConditionsWanted WantedBy(RuleForm form) => new(form.ProjectId, form.Conditions, form.CanRunOnSubtasks);

    /// <summary>Makes <paramref name="rule" /> do what <paramref name="form" /> says, saved by the caller now.</summary>
    private void Write(RuleForm form, Rule rule)
    {
        DateTimeOffset now = clock.GetUtcNow();
        db.RuleActions.RemoveRange(rule.Actions);
        rule.Write(form, now);
        rule.MarkSaved(session.RequirePersonId(), now);
    }

    /// <summary>Keeps what <paramref name="rule" />, saved by the caller now, misses, and that it works better than it did, if it does.</summary>
    private async Task RecoverAsync(Rule rule, CancellationToken cancellationToken)
    {
        RuleFindings found = await faults.FindAsync(rule, cancellationToken);
        rule.KeepMissing(found);
        if (found.Health < rule.Health)
            rule.Find(found.Health);
    }

    /// <summary>The views of <paramref name="rules" /> of the project with <paramref name="projectId" />, with their latest runs, what they name and cannot use, the conditions that name something gone marked and what their comments mention named.</summary>
    private async Task<IReadOnlyList<RuleView>> ViewsOfAsync(long projectId, List<Rule> rules, CancellationToken cancellationToken)
    {
        Dictionary<long, FilterGroup?> filters = rules.ToDictionary(rule => rule.Id, rule => RuleFilter.Read(rule.ConditionsText));
        await stale.MarkAsync(new FilterGroup { Groups = filters.Values.OfType<FilterGroup>().ToList() }, new ThingBounds(null, projectId), cancellationToken);
        IReadOnlyDictionary<long, RecentRuns> recent = await runs.ReadRecentAsync(projectId, cancellationToken);
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(EffectsOf(rules), cancellationToken);
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadAsync(rules, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        return rules.Select(rule => RuleView.From(rule, new RuleReadout(filters[rule.Id], recent.GetValueOrDefault(rule.Id)) { NamedComments = comments, Faults = found[rule] })).ToList();
    }

    /// <summary>The standing Rules of the project with <paramref name="projectId" /> and their actions, in the order they run.</summary>
    private IQueryable<Rule> InOrder(long projectId) =>
        db.Rules.Standing().Where(rule => rule.ProjectId == projectId).Include(rule => rule.Actions.OrderBy(action => action.Position)).Include(rule => rule.Seats).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id);

    /// <summary>Changes the Rules of a project whose Rules the caller may change, holding the project.</summary>
    private Task ChangeRulesAsync(long projectId, Func<List<Rule>, Task> change, CancellationToken cancellationToken) =>
        changes.ChangeOnProjectAsync(projectId, async () =>
        {
            await RequireChangeAsync(projectId, cancellationToken);
            await change(await InOrder(projectId).Include(rule => rule.Namings).AsSplitQuery().ToListAsync(cancellationToken));
        }, cancellationToken);

    /// <summary>As <see cref="ChangeRulesAsync" />, for the Rule with <paramref name="ruleId" /> among them; refuses with <see cref="Refusal.UnknownRule" />.</summary>
    private async Task ChangeRuleAsync(long ruleId, Func<List<Rule>, Rule, Task> change, CancellationToken cancellationToken)
    {
        long projectId = await RequireProjectOfAsync(ruleId, cancellationToken);
        await ChangeRulesAsync(projectId, rules => change(rules, rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule)), cancellationToken)
            .RefuseUnknownProjectAsAsync(Refusal.UnknownRule);
    }

    /// <summary>The id of the project of the standing Rule with <paramref name="ruleId" />; refuses with <see cref="Refusal.UnknownRule" />.</summary>
    private async Task<long> RequireProjectOfAsync(long ruleId, CancellationToken cancellationToken) =>
        await db.Rules.Standing().Where(rule => rule.Id == ruleId).Select(rule => (long?)rule.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownRule);

    private async Task<RuleChoices> ReadChoicesAsync(ChoicesWanted wanted, CancellationToken cancellationToken)
    {
        (long projectId, IReadOnlyCollection<RuleTrigger> triggers) = wanted;
        (bool shouldOffer, bool isNew) = (wanted.ShouldOffer, wanted.IsNew);
        long[] personIds = triggers.Select(trigger => trigger.PersonId).OfType<long>().ToArray();
        long[] teamIds = triggers.Select(trigger => trigger.TeamId).OfType<long>().ToArray();
        long[] fieldIds = triggers.Select(trigger => trigger.FieldId).OfType<long>().ToArray();
        long[] tagIds = triggers.Select(trigger => trigger.TagId).OfType<long>().ToArray();
        long[] formIds = triggers.Select(trigger => trigger.FormId).OfType<long>().ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);

        List<RuleSection> sections = await db.Sections.Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(RuleSection.FROM_SECTION).ToListAsync(cancellationToken);
        List<Person> people = await db.People.AsNoTracking().Where(person => (personIds.Contains(person.Id) || shouldOffer) && person.DeactivatedAt == null || personIds.Contains(person.Id) && !isNew).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.Where(team => shouldOffer || teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id)
            .Select(FilterChoice.FromItem<Team>()).ToListAsync(cancellationToken);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => field.ProjectId == projectId && ((fieldIds.Contains(field.Id) || shouldOffer) && !field.IsOffList || fieldIds.Contains(field.Id) && !isNew))
            .OrderBy(field => field.Position).ThenBy(field => field.Id).ToListAsync(cancellationToken);
        List<TagSummary> tags = await db.Tags
            .Where(tag => tag.Listings.Any(listing => (shouldOffer || isNew && tagIds.Contains(tag.Id)) && listing.ProjectId == projectId || !isNew && tagIds.Contains(tag.Id) && readable.Contains(listing.ProjectId)))
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id).Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        long owningTeamId = await db.Projects.Where(project => project.Id == projectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        List<FilterChoice> forms = await db.Forms.Where(form => form.ProjectId == projectId && (shouldOffer || formIds.Contains(form.Id))).OrderBy(form => form.Name).ThenBy(form => form.Id)
            .Select(FilterChoice.FromItem<Form>()).ToListAsync(cancellationToken);
        RuleChoices choices = new(sections, PersonSummary.ByName(people), teams, fields.Select(CustomFieldSummary.From).ToList(), tags) { Forms = forms };
        if (shouldOffer)
            choices = choices with { Projects = await parts.ReadProjectsAsync(owningTeamId, cancellationToken) };

        long[] assignedIds = wanted.Effects.Select(effect => effect.PersonId).OfType<long>().ToArray();
        return choices.With(await parts.ReadNamesAsync(wanted.Effects, cancellationToken)) with { Assignees = await parts.ReadAssigneesAsync(owningTeamId, shouldOffer ? null : assignedIds, cancellationToken) };
    }

    /// <summary>Refuses unless the caller may see everything <paramref name="trigger" /> names, a section or Form it names is one of the project, a Custom field is on its list and a person is active.</summary>
    private async Task RequireKnownAsync(long projectId, RuleTrigger trigger, CancellationToken cancellationToken)
    {
        if ((await ReadChoicesAsync(new ChoicesWanted(projectId, [trigger]) { IsNew = true }, cancellationToken)).FaultOf(trigger) is { } fault)
            throw new RefusedException(fault);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownSection" /> unless every section <paramref name="effects" /> move to is one of the project with <paramref name="projectId" />.</summary>
    private async Task RequireSectionsAsync(long projectId, IEnumerable<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] named = effects.Where(action => action.Kind == RuleActionKind.MoveToSection).Select(action => action.SectionId).OfType<long>().Distinct().ToArray();
        if (await db.Sections.CountAsync(section => section.ProjectId == projectId && named.Contains(section.Id), cancellationToken) != named.Length)
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>Refuses unless the caller may read the project and change its Rules.</summary>
    private async Task RequireChangeAsync(long projectId, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(await projects.RequireReadAsync(projectId, cancellationToken), cancellationToken))
            throw new RefusedException(Refusal.RuleChangeNotAllowed);
    }

    private async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanWorkAsync(project.TeamId, cancellationToken);

    private void Record(Rule rule, ProjectActivityKind kind) => activity.Record(rule.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = rule.Name });

    /// <summary>What to read for the Rules of a project: what <paramref name="Triggers" /> and <see cref="Effects" /> name and the caller may see.</summary>
    private readonly record struct ChoicesWanted(long ProjectId, IReadOnlyCollection<RuleTrigger> Triggers)
    {
        /// <summary>The actions whose parts are named too.</summary>
        public IReadOnlyCollection<RuleEffect> Effects { get; init; } = [];

        /// <summary>Whether to read everything a Rule of the project can name too.</summary>
        public bool ShouldOffer { get; init; }

        /// <summary>Whether the triggers are yet to be saved, so a deactivated person or a Custom field off the list is left out.</summary>
        public bool IsNew { get; init; }

        /// <summary>What <paramref name="rules" /> of the project with <paramref name="projectId" /> name.</summary>
        public static ChoicesWanted By(long projectId, IReadOnlyCollection<RuleView> rules) =>
            new(projectId, rules.Select(rule => rule.Trigger).ToList()) { Effects = rules.SelectMany(rule => rule.Actions).ToList() };
    }
}
