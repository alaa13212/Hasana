using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateRules(HasanaDbContext db, IRuleFaults faults, IRuleConditions conditions, IRuleActionParts parts, IExpectedOffers offers, IVisibility visibility, TimeProvider clock) : ITemplateRules
{
    public async Task<ProjectRules> ReadAsync(ProjectTemplate template, bool canChange, CancellationToken cancellationToken)
    {
        List<ProjectTemplatePart> saved = await RulesOf(template).AsNoTracking().Include(part => part.SavedBy).OrderBy(part => part.Position).ThenBy(part => part.Id).ToListAsync(cancellationToken);
        List<Rule> rules = saved.Select(part => RuleOf(ContentOf(part))).ToList();
        Dictionary<Rule, RuleFilters> filters = rules.ToDictionary(rule => rule, RuleFilters.Of);
        List<FilterGroup> named = filters.Values.SelectMany(filter => filter.All).ToList();
        await conditions.FollowInTemplateAsync(named, template, cancellationToken);
        List<RuleEffect> effects = rules.SelectMany(rule => rule.Actions).Select(action => action.Effect).ToList();
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(effects, cancellationToken);
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadInTemplateAsync(template, rules, cancellationToken);
        List<RuleView> views = saved.Zip(rules, (part, rule) =>
            RuleView.From(rule, new RuleReadout(filters[rule], null) { Part = part, NamedComments = comments, Faults = found[rule] })).ToList();
        long[] assignedIds = effects.Select(effect => effect.PersonId).OfType<long>().ToArray();
        TemplateRuleChoicesReadout own = new(template.OwnFields(), await parts.ReadAssigneesAsync(template.TeamId, assignedIds, cancellationToken));
        return ProjectRules.From(template, new ProjectRulesReadout(canChange, RuleChoices.In(template, own).With(await ReadNamesAsync(rules, cancellationToken)), views,
            await conditions.NameInTemplateAsync(FilterGroup.Together(named), template, cancellationToken)));
    }

    public async Task<RuleChoices> ReadChoicesAsync(ProjectTemplate template, long? partId, CancellationToken cancellationToken)
    {
        List<ProjectTemplatePart> named = await RulesOf(template).AsNoTracking().Where(part => part.Id == partId).ToListAsync(cancellationToken);
        List<Person> people = await db.People.AsNoTracking().Where(person => person.DeactivatedAt == null).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        RuleChoices offered = RuleChoices.From(new RuleNamesReadout(PersonSummary.ByName(people), teams, [], [], await parts.ReadProjectsAsync(template.TeamId, cancellationToken), [], []));
        TemplateRuleChoicesReadout own = new(template.OwnFields(), await parts.ReadAssigneesAsync(template.TeamId, personIds: null, cancellationToken)) { Expected = await ReadExpectedAsync(template, cancellationToken) };
        return RuleChoices.In(template, own).With(await ReadNamesAsync(named.Select(part => RuleOf(ContentOf(part))).ToList(), cancellationToken)).With(offered);
    }

    public RuleForm ContentOf(ProjectTemplatePart part) => part.Read<RuleForm>();

    public bool IsNamingTeam(ProjectTemplatePart part, long teamId, CancellationToken cancellationToken) =>
        RuleUses.ThingsOf(RuleOf(ContentOf(part)), cancellationToken).ContainsKey((RuleThing.Team, teamId));

    public async Task RequireKnownAsync(TemplateRuleCheck check, CancellationToken cancellationToken)
    {
        (ProjectTemplate template, RuleForm form, RuleForm? saved) = check;
        await conditions.FollowInTemplateAsync(form.AllConditions(), template, cancellationToken);
        await conditions.RequireKnownInTemplateAsync(form.ConditionsBut(saved?.AllConditions() ?? []), template, cancellationToken);

        Rule rule = RuleOf(form);
        List<Rule> rules = saved is null ? [rule] : [rule, RuleOf(saved)];
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadInTemplateAsync(template, rules, cancellationToken);
        HashSet<(RuleThing, long)> known = rules.Skip(1).SelectMany(held => found[held]).Select(item => (item.Part.Thing, item.Part.Id)).ToHashSet();
        if (found[rule].FirstOrDefault(item => item.Part.Step is RuleStepKind.Trigger or RuleStepKind.Action && !known.Contains((item.Part.Thing, item.Part.Id))) is { } fault)
            throw new RefusedException(fault.ToRefusal());

        List<RuleEffect> held = saved?.AllActions.Select(action => action.ToEffect()).OfType<RuleEffect>().ToList() ?? [];
        List<RuleEffect> added = rule.Actions.Select(action => action.Effect).Except(held).ToList();
        foreach (RuleEffect effect in added.Where(effect => effect.Value is not null))
        {
            CustomField field = template.Fields.Single(item => item.Id == effect.FieldId).ToCustomField();
            field.RequireFit(effect.Value!.Value);
        }

        if (added.ExpectedBut(held) is { Count: > 0 } expected)
            (await ReadExpectedAsync(template, cancellationToken)).CheckOffered(expected)?.Throw();

        await RequireProjectsAsync(template, added, cancellationToken);
    }

    /// <summary>What the caller picks from for an Expected deliverable that a Rule of <paramref name="template" /> adds.</summary>
    private async Task<ExpectedDeliverableOptions> ReadExpectedAsync(ProjectTemplate template, CancellationToken cancellationToken) =>
        ExpectedDeliverableOptions.InTemplate(await offers.ReadAsync(new ExpectedOfferPlace(template.TeamId) { ProjectTemplateId = template.Id }, cancellationToken), template.Roles);

    private IQueryable<ProjectTemplatePart> RulesOf(ProjectTemplate template) =>
        db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == template.Id && part.Kind == ProjectTemplatePartKind.Rule);

    /// <summary>The Rule <paramref name="form" /> makes, which no project has.</summary>
    private Rule RuleOf(RuleForm form)
    {
        Rule rule = new() { Holder = RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID) };
        rule.Write(form, clock.GetUtcNow());
        return rule;
    }

    /// <summary>What the triggers and actions of <paramref name="rules" /> name, as far as the caller may see it.</summary>
    private async Task<RuleChoices> ReadNamesAsync(IReadOnlyList<Rule> rules, CancellationToken cancellationToken)
    {
        long[] personIds = rules.Select(rule => rule.TriggerPersonId).OfType<long>().ToArray();
        long[] teamIds = rules.Select(rule => rule.TriggerTeamId).OfType<long>().ToArray();
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        return RuleChoices.Of(people, teams).With(await parts.ReadNamesAsync(rules.SelectMany(rule => rule.Actions).Select(action => action.Effect).ToList(), cancellationToken));
    }

    /// <summary>Refuses unless each other project <paramref name="effects" /> name is one the caller may read, of the team that owns <paramref name="template" />.</summary>
    private async Task RequireProjectsAsync(ProjectTemplate template, IEnumerable<RuleEffect> effects, CancellationToken cancellationToken)
    {
        long[] namedIds = effects.Select(effect => effect.ProjectId).OfType<long>().Where(id => id != ProjectTemplate.NEW_PROJECT_ID).Distinct().ToArray();
        if (namedIds.Length == 0)
            return;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> teamIds = await db.Projects.Where(scope.Projects).Where(project => namedIds.Contains(project.Id)).Select(project => project.TeamId).ToListAsync(cancellationToken);
        if (teamIds.Count != namedIds.Length)
            throw new RefusedException(Refusal.UnknownProject);

        if (teamIds.Exists(teamId => teamId != template.TeamId))
            throw new RefusedException(Refusal.RuleProjectOfOtherTeam);
    }
}
