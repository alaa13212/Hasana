using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateRules(HasanaDbContext db, IRuleFaults faults, IRuleConditions conditions, IRuleActionParts parts, IVisibility visibility, TimeProvider clock) : ITemplateRules
{
    public async Task<ProjectRules> ReadAsync(ProjectTemplate template, bool canChange, CancellationToken cancellationToken)
    {
        List<ProjectTemplatePart> saved = await RulesOf(template).AsNoTracking().Include(part => part.SavedBy).OrderBy(part => part.Position).ThenBy(part => part.Id).ToListAsync(cancellationToken);
        List<Rule> rules = saved.Select(part => RuleOf(ContentOf(part))).ToList();
        List<FilterGroup> named = rules.Select(rule => RuleFilter.Read(rule.ConditionsText)).OfType<FilterGroup>().ToList();
        await conditions.FollowInTemplateAsync(named, template, cancellationToken);
        Queue<FilterGroup> followed = new(named);
        List<RuleEffect> effects = rules.SelectMany(rule => rule.Actions).Select(action => action.Effect).ToList();
        IReadOnlyDictionary<string, string> comments = await parts.NameCommentsAsync(effects, cancellationToken);
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadInTemplateAsync(template, rules, cancellationToken);
        List<RuleView> views = saved.Zip(rules, (part, rule) =>
            RuleView.From(rule, new RuleReadout(rule.ConditionsText is null ? null : followed.Dequeue(), null) { Part = part, NamedComments = comments, Faults = found[rule] })).ToList();
        RuleChoices choices = await ReadNamesAsync(template, rules, cancellationToken);
        long[] assignedIds = effects.Select(effect => effect.PersonId).OfType<long>().ToArray();
        return ProjectRules.From(template, new ProjectRulesReadout(canChange, choices with { Assignees = await parts.ReadAssigneesAsync(template.TeamId, assignedIds, cancellationToken) }, views,
            await conditions.NameInTemplateAsync(new FilterGroup { Groups = named }, template, cancellationToken)));
    }

    public async Task<RuleChoices> ReadChoicesAsync(ProjectTemplate template, long? partId, CancellationToken cancellationToken)
    {
        List<ProjectTemplatePart> named = await RulesOf(template).AsNoTracking().Where(part => part.Id == partId).ToListAsync(cancellationToken);
        List<Person> people = await db.People.AsNoTracking().Where(person => person.DeactivatedAt == null).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        RuleChoices offered = RuleChoices.NONE with
        {
            People = PersonSummary.ByName(people),
            Teams = teams,
            Projects = await parts.ReadProjectsAsync(template.TeamId, cancellationToken),
        };
        RuleChoices choices = await ReadNamesAsync(template, named.Select(part => RuleOf(ContentOf(part))).ToList(), cancellationToken);
        return choices.With(offered) with { Assignees = await parts.ReadAssigneesAsync(template.TeamId, personIds: null, cancellationToken) };
    }

    public RuleForm ContentOf(ProjectTemplatePart part) => part.Read<RuleForm>();

    public bool IsNamingTeam(ProjectTemplatePart part, long teamId, CancellationToken cancellationToken) =>
        RuleUses.ThingsOf(RuleOf(ContentOf(part)), cancellationToken).ContainsKey((RuleThing.Team, teamId));

    public async Task RequireKnownAsync(TemplateRuleCheck check, CancellationToken cancellationToken)
    {
        (ProjectTemplate template, RuleForm form, RuleForm? saved) = check;
        await conditions.FollowInTemplateAsync(form.Conditions, template, cancellationToken);
        if (form.Conditions is { } wanted && (saved is null || !RuleFilter.IsSame(wanted, saved.Conditions)))
            await conditions.RequireKnownInTemplateAsync(wanted, template, cancellationToken);

        Rule rule = RuleOf(form);
        List<Rule> rules = saved is null ? [rule] : [rule, RuleOf(saved)];
        IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>> found = await faults.ReadInTemplateAsync(template, rules, cancellationToken);
        HashSet<(RuleThing, long)> known = rules.Skip(1).SelectMany(held => found[held]).Select(item => (item.Part.Thing, item.Part.Id)).ToHashSet();
        if (found[rule].FirstOrDefault(item => item.Part.Step != RuleStepKind.Conditions && !known.Contains((item.Part.Thing, item.Part.Id))) is { } fault)
            throw new RefusedException(fault.ToRefusal());

        List<RuleEffect> held = saved?.Actions.Select(action => action.ToEffect()).OfType<RuleEffect>().ToList() ?? [];
        List<RuleEffect> added = rule.Actions.Select(action => action.Effect).Except(held).ToList();
        foreach (RuleEffect effect in added.Where(effect => effect.Value is not null))
        {
            CustomField field = template.Fields.Single(item => item.Id == effect.FieldId).ToCustomField();
            FieldAnswer value = effect.Value!.Value;
            field.Accept(new SetFieldValueForm { Text = value.Text ?? string.Empty, Number = value.Number, OptionId = value.OptionId });
        }

        await RequireProjectsAsync(template, added, cancellationToken);
    }

    private IQueryable<ProjectTemplatePart> RulesOf(ProjectTemplate template) =>
        db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == template.Id && part.Kind == ProjectTemplatePartKind.Rule);

    /// <summary>The Rule <paramref name="form" /> makes, which no project has.</summary>
    private Rule RuleOf(RuleForm form)
    {
        Rule rule = new() { Holder = RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID) };
        rule.Write(form, clock.GetUtcNow());
        return rule;
    }

    /// <summary>The sections, Custom fields, Tags, Forms and roles of <paramref name="template" />, and what <paramref name="rules" /> name besides, as far as the caller may see it.</summary>
    private async Task<RuleChoices> ReadNamesAsync(ProjectTemplate template, IReadOnlyList<Rule> rules, CancellationToken cancellationToken)
    {
        long[] personIds = rules.Select(rule => rule.TriggerPersonId).OfType<long>().ToArray();
        long[] teamIds = rules.Select(rule => rule.TriggerTeamId).OfType<long>().ToArray();
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        List<FilterChoice> teams = await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken);
        return RuleChoices.In(template, template.OwnFields()).With(RuleChoices.NONE with { People = PersonSummary.ByName(people), Teams = teams })
            .With(await parts.ReadNamesAsync(rules.SelectMany(rule => rule.Actions).Select(action => action.Effect).ToList(), cancellationToken));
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
