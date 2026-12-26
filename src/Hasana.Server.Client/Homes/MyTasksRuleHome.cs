using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>The My Tasks of the person with <paramref name="personId" />, who is signed in, as what a Rule belongs to.</summary>
internal sealed class MyTasksRuleHome(long personId, IRuleService rules, ITaskFilterService filters) : IRuleHome
{
    public bool IsTemplate => false;

    public RuleHolder Holder => RuleHolder.OfPerson(personId);

    public string ListPath => RuleLink.ListPathOf(Holder);

    public Task<ProjectRules> ReadRulesAsync(CancellationToken cancellationToken) => rules.GetMyRulesAsync(cancellationToken);

    public Task<RuleChoices> ReadChoicesAsync(long? ruleId, CancellationToken cancellationToken) => rules.GetMyRuleChoicesAsync(ruleId, cancellationToken);

    public Task<FilterChoices> ReadConditionChoicesAsync(RuleChoices offered, CancellationToken cancellationToken) => filters.GetChoicesAsync(projectId: null, cancellationToken);

    public Task<SavedRule> SaveAsync(RuleForm form) => rules.SaveRuleAsync(form, CancellationToken.None);

    public Task SetOnAsync(long ruleId, bool isOn) => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId, IsOn = isOn }, CancellationToken.None);
}
