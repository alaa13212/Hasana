using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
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
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Search;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleService(
    HasanaDbContext db,
    IWorkChanges changes,
    IRuleAccess access,
    IVisibility visibility,
    IRuleConditions conditions,
    IStaleConditions stale,
    IRuleRunReader runs,
    IRuleActionParts parts,
    IRuleFaults faults,
    IExpectedOffers offers,
    ISearchNamer namer,
    ICurrentSession session,
    TimeProvider clock) : IRuleService
{
    public Task<ProjectRules> GetRulesAsync(long projectId, CancellationToken cancellationToken) => ReadRulesAsync(RuleHolder.OfProject(projectId), cancellationToken);

    public Task<ProjectRules> GetIntakeRulesAsync(long teamId, CancellationToken cancellationToken) => ReadRulesAsync(RuleHolder.OfIntake(teamId), cancellationToken);

    public Task<ProjectRules> GetMyRulesAsync(CancellationToken cancellationToken) => ReadRulesAsync(RuleHolder.OfPerson(session.RequirePersonId()), cancellationToken);

    public Task<RuleChoices> GetRuleChoicesAsync(long projectId, long? ruleId, CancellationToken cancellationToken) => OfferChoicesAsync(RuleHolder.OfProject(projectId), ruleId, cancellationToken);

    public Task<RuleChoices> GetIntakeRuleChoicesAsync(long teamId, long? ruleId, CancellationToken cancellationToken) => OfferChoicesAsync(RuleHolder.OfIntake(teamId), ruleId, cancellationToken);

    public Task<RuleChoices> GetMyRuleChoicesAsync(long? ruleId, CancellationToken cancellationToken) => OfferChoicesAsync(RuleHolder.OfPerson(session.RequirePersonId()), ruleId, cancellationToken);

    public async Task<SavedRule> SaveRuleAsync(RuleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        parts.StoreComments(form.AllActions, cancellationToken);
        List<RuleEffect> effects = form.AllActions.Select(action => action.ToEffect()!.Value).ToList();
        IReadOnlyList<FilterGroup?> sent = form.CopyConditions();
        Rule? saved = null;
        await ChangeRulesAsync(form.Holder, async rules =>
        {
            form.PutBackConditions(sent);
            await db.HoldNamedPeopleAsync(form.NamedPersonIds(), cancellationToken);
            RuleTrigger trigger = form.Trigger.ToTrigger()!.Value;
            if (form.RuleId is { } ruleId)
            {
                saved = rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule);
                RuleView view = RuleView.From(saved);
                await KeepHiddenAsync(form, view, cancellationToken);
                await conditions.FollowAsync(form.AllConditions(), form.Holder, cancellationToken);
                IReadOnlyList<FilterGroup> held = view.AllConditions();
                await stale.MarkAsync(FilterGroup.Together(held), new ThingBounds(null, form.Holder.ProjectId), cancellationToken);
                if (form.IsAsSaved(view) && !await parts.SeatAsync(saved, form.ChosenPersonIds(), cancellationToken))
                    return;

                if (form.Version != saved.Version)
                    throw new RefusedException(Refusal.RuleSavedMeanwhile);

                if (trigger != saved.Trigger)
                    await RequireKnownAsync(form.Holder, trigger, cancellationToken);

                List<RuleEffect> done = view.ActionsInside().ToList();
                List<RuleEffect> changed = effects.Except(done).ToList();
                RequireNoRolesBut(done, changed);
                await RequireSectionsAsync(form.Holder, changed, cancellationToken);
                await parts.RequireKnownAsync(form.Holder, changed, cancellationToken);
                await RequireOfferedAsync(form.Holder, changed.ExpectedBut(done), cancellationToken);
                await conditions.RequireKnownAsync(form.ConditionsBut(held), form.Holder, cancellationToken);
                Write(form, saved);
                await parts.SeatAsync(saved, form.ChosenPersonIds(), cancellationToken);
                await KeepNamedAsync(saved, cancellationToken);
                await RecoverAsync(saved, cancellationToken);
                await access.RecordAsync(new RuleNews(saved, ProjectActivityKind.RuleChanged) { NameBefore = view.Name }, cancellationToken);
                return;
            }

            if (rules.Count >= Rule.MAX_PER_HOLDER)
                throw new RefusedException(Refusal.TooManyRules);

            await conditions.FollowAsync(form.AllConditions(), form.Holder, cancellationToken);
            await RequireKnownAsync(form.Holder, trigger, cancellationToken);
            RequireNoRolesBut([], effects);
            await RequireSectionsAsync(form.Holder, effects, cancellationToken);
            await parts.RequireKnownAsync(form.Holder, effects, cancellationToken);
            await RequireOfferedAsync(form.Holder, effects.ExpectedBut([]), cancellationToken);
            await conditions.RequireKnownAsync(form.AllConditions(), form.Holder, cancellationToken);
            saved = new Rule { Holder = form.Holder, Position = rules.Count + 1 };
            saved.SwitchOn(clock.GetUtcNow());
            Write(form, saved);
            await parts.SeatAsync(saved, [], cancellationToken);
            await KeepNamedAsync(saved, cancellationToken);
            db.Rules.Add(saved);
            await access.RecordAsync(new RuleNews(saved, ProjectActivityKind.RuleMade), cancellationToken);
        }, cancellationToken);
        return SavedRule.From(saved!);
    }

    public async Task<RuleMatches> CountMatchesAsync(RuleMatchForm form, CancellationToken cancellationToken)
    {
        await access.RequireChangeAsync(form.Holder, cancellationToken);
        return new RuleMatches(await conditions.CountOpenAsync(form, cancellationToken));
    }

    public async Task<RuleRunList> GetRunsAsync(RuleRunsQuery query, CancellationToken cancellationToken)
    {
        RuleHolder holder = await RequireHolderOfAsync(query.RuleId, cancellationToken);
        await access.ReadAsync(holder, cancellationToken).RefuseUnknownProjectAsAsync(Refusal.UnknownRule);
        return await runs.ReadAsync(query, holder, cancellationToken);
    }

    public async Task<long> DuplicateRuleAsync(DuplicateRuleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Rule? copy = null;
        await ChangeRuleAsync(form.RuleId, async (rules, rule) =>
        {
            if (rules.Count >= Rule.MAX_PER_HOLDER)
                throw new RefusedException(Refusal.TooManyRules);

            await db.HoldFieldsNamedAsync(rule.FieldNamings.Select(naming => naming.Field), cancellationToken);
            Dictionary<NamedField, long[]> called = await db.RuleFieldNamings.AsNoTracking().Where(naming => naming.RuleId == rule.Id).ToDictionaryAsync(naming => naming.Field, naming => naming.FieldIds, cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            copy = rule.Copy(form.Name.Trim(), now);
            copy.KeepFieldsNamed(called);
            copy.MarkSaved(session.RequirePersonId(), now);
            rules.Insert(rules.IndexOf(rule) + 1, copy);
            PositionedList.Number(rules);
            db.Rules.Add(copy);
            await access.RecordAsync(new RuleNews(copy, ProjectActivityKind.RuleMade), cancellationToken);
        }, cancellationToken);
        return copy!.Id;
    }

    public Task SetOnAsync(RuleSwitchForm form, CancellationToken cancellationToken) =>
        ChangeRuleAsync(form.RuleId, async (_, rule) =>
        {
            if (rule.IsOn == form.IsOn)
                return;

            if (form.IsOn)
                rule.SwitchOn(clock.GetUtcNow());
            else
                rule.SwitchOff();

            await access.RecordAsync(new RuleNews(rule, form.IsOn ? ProjectActivityKind.RuleSwitchedOn : ProjectActivityKind.RuleSwitchedOff), cancellationToken);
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
            await access.RecordAsync(new RuleNews(rule, ProjectActivityKind.RuleDeleted), cancellationToken);
            rule.Remove(clock.GetUtcNow());
        }, cancellationToken);

    private static IEnumerable<RuleEffect> EffectsOf(IEnumerable<Rule> rules) => rules.SelectMany(rule => rule.Actions).Select(action => action.Effect);

    /// <summary>Refuses unless each Template role <paramref name="effects" /> name is one the Rule came with, among <paramref name="held" />: a project has none to choose.</summary>
    private static void RequireNoRolesBut(IEnumerable<RuleEffect> held, IEnumerable<RuleEffect> effects)
    {
        if (effects.SelectMany(effect => effect.RoleIds).Except(held.SelectMany(effect => effect.RoleIds)).Any())
            throw new RefusedException(Refusal.UnknownTemplateRole);
    }

    private async Task<ProjectRules> ReadRulesAsync(RuleHolder holder, CancellationToken cancellationToken)
    {
        RulePlace place = await access.ReadAsync(holder, cancellationToken);
        List<Rule> rules = await InOrder(holder).AsNoTracking().Include(rule => rule.SavedBy).ToListAsync(cancellationToken);
        IReadOnlyList<RuleView> views = await ViewsOfAsync(holder, rules, cancellationToken);
        RuleChoices choices = await ReadChoicesAsync(ChoicesWanted.By(holder, views), cancellationToken);
        FilterGroup named = FilterGroup.Together(views.SelectMany(rule => rule.AllConditions()));
        SearchNames names = await namer.NameAsync(new SearchNameForm { Where = named }, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        return place.ToRules(new ProjectRulesReadout(place.CanChange, choices, views, names));
    }

    /// <summary>Everything a Rule of <paramref name="holder" /> may name, with what the one with <paramref name="ruleId" /> names already; for a caller who may change the Rules.</summary>
    private async Task<RuleChoices> OfferChoicesAsync(RuleHolder holder, long? ruleId, CancellationToken cancellationToken)
    {
        await access.RequireChangeAsync(holder, cancellationToken);
        List<Rule> named = await InOrder(holder).AsNoTracking().Where(rule => rule.Id == ruleId).ToListAsync(cancellationToken);
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(EffectsOf(named), cancellationToken);
        List<RuleView> views = named.Select(rule => RuleView.From(rule, new RuleReadout(RuleFilters.NONE, null) { NamedComments = comments })).ToList();
        return await ReadChoicesAsync(ChoicesWanted.By(holder, views) with { ShouldOffer = true }, cancellationToken);
    }

    /// <summary>
    ///     Has <paramref name="form" /> of an Intake keep the conditions of <paramref name="saved" />, each in the Rule itself or in its own Branch, that are as the caller reads them, who may not
    ///     know all of them. Refuses with <see cref="Refusal.RuleHiddenConditionLost" /> when one the caller may not know cannot be kept so.
    /// </summary>
    private async Task KeepHiddenAsync(RuleForm form, RuleView saved, CancellationToken cancellationToken)
    {
        if (!form.Holder.IsIntake)
            return;

        List<IConditioned> held = saved.ConditionedParts().Where(part => part.Conditions is not null).ToList();
        List<FilterGroup> shown = held.Select(part => part.Conditions!.Copy()).ToList();
        await conditions.FollowAsync(shown, form.Holder, cancellationToken);
        await conditions.HideAsync(new Dictionary<long, FilterGroup> { [saved.Id] = FilterGroup.Together(shown) }, cancellationToken);
        foreach (IConditionedForm part in form.ConditionedParts().Where(part => part.Conditions is not null))
        {
            int index = held.FindIndex(kept => kept.BranchId == part.BranchId);
            if (index < 0 && part.CopyOf is { } sourceId)
                index = held.FindIndex(kept => kept.BranchId == sourceId);

            if (index >= 0 && RuleFilter.IsSame(part.Conditions, shown[index]))
                part.Conditions = held[index].Conditions!.Copy();
            else if (part.Conditions!.AllConditions().Any(condition => condition is { Field: FilterField.CustomField, CustomName: null }))
                throw new RefusedException(form.Version == saved.Version ? Refusal.RuleHiddenConditionLost : Refusal.RuleSavedMeanwhile);
        }
    }

    /// <summary>Keeps what <paramref name="rule" />, as it is written now, names.</summary>
    private async Task KeepNamedAsync(Rule rule, CancellationToken cancellationToken)
    {
        rule.KeepNamed(RuleUses.ThingsOf(rule, cancellationToken));
        IReadOnlyCollection<NamedField> fields = RuleUses.FieldNamesOf(rule);
        string[] names = fields.Select(field => field.Name).ToArray();
        var called = names.Length == 0
            ? []
            : await db.OfferedFields().Where(field => names.Contains(field.Name.ToLower())).Select(field => new { field.Id, field.Name, field.Kind }).ToListAsync(cancellationToken);
        ILookup<NamedField, long> ids = called.ToLookup(field => new NamedField(field.Name, field.Kind), field => field.Id);
        rule.KeepFieldsNamed(fields.ToDictionary(field => field, field => ids[field].ToArray()));
    }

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

    /// <summary>The views of <paramref name="rules" /> of <paramref name="holder" />, with their latest runs, what they name and cannot use, the conditions that name something gone marked, those on a Custom field the caller may not know hidden, and what their comments mention named.</summary>
    private async Task<IReadOnlyList<RuleView>> ViewsOfAsync(RuleHolder holder, List<Rule> rules, CancellationToken cancellationToken)
    {
        Dictionary<long, RuleFilters> filters = rules.ToDictionary(rule => rule.Id, RuleFilters.Of);
        Dictionary<long, FilterGroup> named = filters.ToDictionary(filter => filter.Key, filter => FilterGroup.Together(filter.Value.All));
        FilterGroup all = FilterGroup.Together(named.Values);
        await stale.MarkAsync(all, new ThingBounds(null, holder.ProjectId), cancellationToken);
        foreach (FilterCondition condition in all.AllConditions())
            condition.IsUnavailable = RuleFilter.IsGone(condition, holder);

        if (holder.IsIntake)
            await conditions.HideAsync(named, cancellationToken);

        IReadOnlyDictionary<long, RecentRuns> recent = await runs.ReadRecentAsync(holder, cancellationToken);
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(EffectsOf(rules), cancellationToken);
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadAsync(rules, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        return rules.Select(rule => RuleView.From(rule, new RuleReadout(filters[rule.Id], recent.GetValueOrDefault(rule.Id)) { NamedComments = comments, Faults = found[rule] })).ToList();
    }

    /// <summary>The standing Rules of <paramref name="holder" /> and their actions, in the order they run.</summary>
    private IQueryable<Rule> InOrder(RuleHolder holder) =>
        db.Rules.Of(holder).Include(rule => rule.Actions.OrderBy(action => action.Position)).Include(rule => rule.Seats).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id);

    /// <summary>Changes the Rules of <paramref name="holder" />, held, for a caller who may change them.</summary>
    private Task ChangeRulesAsync(RuleHolder holder, Func<List<Rule>, Task> change, CancellationToken cancellationToken) =>
        new RuleHold(holder).ChangeAsync(changes, async () =>
        {
            await access.RequireChangeAsync(holder, cancellationToken);
            await change(await InOrder(holder).Include(rule => rule.Namings).Include(rule => rule.FieldNamings).AsSplitQuery().ToListAsync(cancellationToken));
        }, cancellationToken);

    /// <summary>As <see cref="ChangeRulesAsync" />, for the Rule with <paramref name="ruleId" /> among them; refuses with <see cref="Refusal.UnknownRule" />.</summary>
    private async Task ChangeRuleAsync(long ruleId, Func<List<Rule>, Rule, Task> change, CancellationToken cancellationToken)
    {
        RuleHolder holder = await RequireHolderOfAsync(ruleId, cancellationToken);
        await ChangeRulesAsync(holder, rules => change(rules, rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule)), cancellationToken)
            .RefuseUnknownProjectAsAsync(Refusal.UnknownRule);
    }

    /// <summary>What the standing Rule with <paramref name="ruleId" /> belongs to; refuses with <see cref="Refusal.UnknownRule" />.</summary>
    private async Task<RuleHolder> RequireHolderOfAsync(long ruleId, CancellationToken cancellationToken) =>
        await db.Rules.Standing().Where(rule => rule.Id == ruleId).Select(rule => (RuleHolder?)new RuleHolder(rule.ProjectId, rule.TeamId, rule.PersonId)).SingleOrDefaultAsync(cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownRule);

    private async Task<RuleChoices> ReadChoicesAsync(ChoicesWanted wanted, CancellationToken cancellationToken)
    {
        (RuleHolder holder, IReadOnlyCollection<RuleTrigger> triggers) = wanted;
        (bool shouldOffer, bool isNew) = (wanted.ShouldOffer, wanted.IsNew);
        long[] personIds = triggers.Select(trigger => trigger.PersonId).OfType<long>().ToArray();
        long[] teamIds = triggers.Select(trigger => trigger.TeamId).OfType<long>().ToArray();
        long[] fieldIds = triggers.Select(trigger => trigger.FieldId).OfType<long>().ToArray();
        long[] tagIds = triggers.Select(trigger => trigger.TagId).OfType<long>().ToArray();
        long[] formIds = triggers.Select(trigger => trigger.FormId).OfType<long>().ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Project> readable = db.Projects.Where(scope.Projects);
        IQueryable<Project> own = !holder.IsProject ? readable : db.Projects.Where(project => project.Id == holder.ProjectId);
        IQueryable<Project> offered = !holder.IsProject ? readable.Where(Project.IsActive) : own;

        List<RuleSection> sections = await ReadSectionsAsync(holder, cancellationToken);
        bool shouldOfferPeople = shouldOffer && !holder.IsPerson;
        List<Person> people = await db.People.AsNoTracking().Where(person => (personIds.Contains(person.Id) || shouldOfferPeople) && person.DeactivatedAt == null || personIds.Contains(person.Id) && !isNew).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await (isNew ? db.Teams.InUse() : db.Teams).Where(team => shouldOfferPeople || teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id)
            .Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => fieldIds.Contains(field.Id) && (!isNew || !field.IsOffList) && own.Any(project => project.Id == field.ProjectId)
                            || shouldOffer && !field.IsOffList && offered.Any(project => project.Id == field.ProjectId))
            .OrderBy(field => field.Project.Name).ThenBy(field => field.ProjectId).ThenBy(field => field.Position).ThenBy(field => field.Id).ToListAsync(cancellationToken);
        List<TagSummary> tags = await db.Tags
            .Where(tag => tag.Listings.Any(listing => shouldOffer && offered.Any(project => project.Id == listing.ProjectId) || isNew && tagIds.Contains(tag.Id) && own.Any(project => project.Id == listing.ProjectId)
                                                    || !isNew && tagIds.Contains(tag.Id) && readable.Any(project => project.Id == listing.ProjectId)))
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id).Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        List<FilterChoice> forms = await db.Forms.Where(form => form.ProjectId == holder.ProjectId && (shouldOffer || formIds.Contains(form.Id))).OrderBy(form => form.Name).ThenBy(form => form.Id)
            .Select(FilterChoice.FromItem<Form>()).ToListAsync(cancellationToken);
        RuleChoices named = await parts.ReadNamesAsync(wanted.Effects, cancellationToken);
        return RuleChoices.From(new RuleChoicesReadout(
            sections,
            PersonSummary.ByName(people),
            teams,
            fields.Select(CustomFieldSummary.From).ToList(),
            tags,
            forms,
            shouldOfferPeople ? await parts.ReadProjectsAsync(await ReadOwningTeamIdAsync(holder, cancellationToken), cancellationToken) : [],
            await ReadAssigneesAsync(wanted, cancellationToken),
            holder,
            !holder.IsProject
                ? await NameProjectsAsync(fields.Select(field => field.Id).Union(named.Fields.Select(field => field.Id)).ToArray(), cancellationToken)
                : new Dictionary<long, string>())
        {
            Expected = shouldOfferPeople ? await ReadExpectedAsync(holder, cancellationToken) : ExpectedDeliverableOptions.NONE,
        }).With(named);
    }

    /// <summary>What the caller picks from for an Expected deliverable that a Rule of <paramref name="holder" />, a project or an Intake, adds.</summary>
    private async Task<ExpectedDeliverableOptions> ReadExpectedAsync(RuleHolder holder, CancellationToken cancellationToken) =>
        ExpectedDeliverableOptions.InRule(await offers.ReadAsync(new ExpectedOfferPlace(await ReadOwningTeamIdAsync(holder, cancellationToken)) { ProjectId = holder.ProjectId }, cancellationToken));

    /// <summary>Refuses unless a Rule of <paramref name="holder" /> offers the caller each kind and approver that <paramref name="added" /> name.</summary>
    private async Task RequireOfferedAsync(RuleHolder holder, IReadOnlyList<ExpectedDeliverableValues> added, CancellationToken cancellationToken)
    {
        if (added.Count > 0)
            (await ReadExpectedAsync(holder, cancellationToken)).CheckOffered(added)?.Throw();
    }

    /// <summary>The sections a Rule of <paramref name="holder" /> may name, in their order; none for an Intake.</summary>
    private Task<List<RuleSection>> ReadSectionsAsync(RuleHolder holder, CancellationToken cancellationToken) => holder.IsPerson
        ? db.MyTaskSections.Where(section => section.PersonId == holder.PersonId && section.RemovedAt == null).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(RuleSection.FROM_MY_SECTION).ToListAsync(cancellationToken)
        : db.Sections.Where(section => section.ProjectId == holder.ProjectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(RuleSection.FROM_SECTION).ToListAsync(cancellationToken);

    /// <summary>The id of the team that looks after the Rules of <paramref name="holder" />, a project or an Intake.</summary>
    private async Task<long> ReadOwningTeamIdAsync(RuleHolder holder, CancellationToken cancellationToken) =>
        holder.TeamId ?? await db.Projects.Where(project => project.Id == holder.ProjectId).Select(project => project.TeamId).SingleAsync(cancellationToken);

    /// <summary>Whom the Rules of <paramref name="wanted" /> assign tasks to, or everyone they may; nobody for a person's Rules.</summary>
    private async Task<IReadOnlyList<RuleAssignee>> ReadAssigneesAsync(ChoicesWanted wanted, CancellationToken cancellationToken)
    {
        if (wanted.Holder.IsPerson)
            return [];

        long owningTeamId = await ReadOwningTeamIdAsync(wanted.Holder, cancellationToken);
        long[]? personsToPlace = wanted.ShouldOffer ? null : wanted.Effects.Select(effect => effect.PersonId).OfType<long>().ToArray();
        return wanted.Holder.IsIntake ? await parts.ReadMembersAsync(owningTeamId, personsToPlace, cancellationToken) : await parts.ReadAssigneesAsync(owningTeamId, personsToPlace, cancellationToken);
    }

    /// <summary>The names of the projects of the Custom fields with <paramref name="fieldIds" />, by the id of the field.</summary>
    private async Task<IReadOnlyDictionary<long, string>> NameProjectsAsync(long[] fieldIds, CancellationToken cancellationToken) =>
        await db.CustomFields.Where(field => fieldIds.Contains(field.Id)).Select(field => new { field.Id, field.Project.Name }).ToDictionaryAsync(field => field.Id, field => field.Name, cancellationToken);

    /// <summary>Refuses unless the caller may see everything <paramref name="trigger" /> names, a section or Form it names is one of the project, a Custom field is on its list or for an Intake or a person on one the caller may read, and a person is active.</summary>
    private async Task RequireKnownAsync(RuleHolder holder, RuleTrigger trigger, CancellationToken cancellationToken)
    {
        if ((await ReadChoicesAsync(new ChoicesWanted(holder, [trigger]) { IsNew = true }, cancellationToken)).FaultOf(trigger) is { } fault)
            throw new RefusedException(fault);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownSection" /> unless every section <paramref name="effects" /> move to is one of <paramref name="holder" />.</summary>
    private async Task RequireSectionsAsync(RuleHolder holder, IEnumerable<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] named = effects.Where(action => action.Kind is RuleActionKind.MoveToSection or RuleActionKind.MoveToMySection).Select(action => action.SectionId).OfType<long>().Distinct().ToArray();
        if (named.Length > 0 && named.Except((await ReadSectionsAsync(holder, cancellationToken)).Select(section => section.Id)).Any())
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>What to read for the Rules of a project, an Intake or a person: what <paramref name="Triggers" /> and <see cref="Effects" /> name and the caller may see.</summary>
    private readonly record struct ChoicesWanted(RuleHolder Holder, IReadOnlyCollection<RuleTrigger> Triggers)
    {
        /// <summary>The actions whose parts are named too.</summary>
        public IReadOnlyCollection<RuleEffect> Effects { get; init; } = [];

        /// <summary>Whether to read everything a Rule of the same place can name too.</summary>
        public bool ShouldOffer { get; init; }

        /// <summary>Whether the triggers are yet to be saved, so a deactivated person or a Custom field off the list is left out.</summary>
        public bool IsNew { get; init; }

        /// <summary>What <paramref name="rules" /> of <paramref name="holder" /> name.</summary>
        public static ChoicesWanted By(RuleHolder holder, IReadOnlyCollection<RuleView> rules) =>
            new(holder, rules.Select(rule => rule.Trigger).ToList()) { Effects = rules.SelectMany(rule => rule.ActionsInside()).ToList() };
    }
}
