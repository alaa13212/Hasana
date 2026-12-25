using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>The project with <paramref name="projectId" />, as what a Rule belongs to.</summary>
internal sealed class ProjectRuleHome(long projectId, IRuleService rules, ITaskFilterService filters) : IRuleHome
{
    public bool IsTemplate => false;

    public RuleHolder Holder => RuleHolder.OfProject(projectId);

    public string ListPath => ProjectLink.RulesPathOf(projectId);

    public Task<ProjectRules> ReadRulesAsync(CancellationToken cancellationToken) => rules.GetRulesAsync(projectId, cancellationToken);

    public Task<RuleChoices> ReadChoicesAsync(long? ruleId, CancellationToken cancellationToken) => rules.GetRuleChoicesAsync(projectId, ruleId, cancellationToken);

    public Task<FilterChoices> ReadConditionChoicesAsync(RuleChoices offered, CancellationToken cancellationToken) => filters.GetChoicesAsync(projectId, cancellationToken);

    public Task<SavedRule> SaveAsync(RuleForm form) => rules.SaveRuleAsync(form, CancellationToken.None);

    public Task SetOnAsync(long ruleId, bool isOn) => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId, IsOn = isOn }, CancellationToken.None);
}
