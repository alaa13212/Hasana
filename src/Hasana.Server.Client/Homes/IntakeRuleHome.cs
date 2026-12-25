using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>The Intake of the team with <paramref name="teamId" />, as what a Rule belongs to.</summary>
internal sealed class IntakeRuleHome(long teamId, IRuleService rules, ITaskFilterService filters) : IRuleHome
{
    public bool IsTemplate => false;

    public RuleHolder Holder => RuleHolder.OfIntake(teamId);

    public string ListPath => RuleLink.ListPathOf(Holder);

    public Task<ProjectRules> ReadRulesAsync(CancellationToken cancellationToken) => rules.GetIntakeRulesAsync(teamId, cancellationToken);

    public Task<RuleChoices> ReadChoicesAsync(long? ruleId, CancellationToken cancellationToken) => rules.GetIntakeRuleChoicesAsync(teamId, ruleId, cancellationToken);

    public Task<FilterChoices> ReadConditionChoicesAsync(RuleChoices offered, CancellationToken cancellationToken) => filters.GetChoicesAsync(projectId: null, cancellationToken);

    public Task<SavedRule> SaveAsync(RuleForm form) => rules.SaveRuleAsync(form, CancellationToken.None);

    public Task SetOnAsync(long ruleId, bool isOn) => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId, IsOn = isOn }, CancellationToken.None);
}
