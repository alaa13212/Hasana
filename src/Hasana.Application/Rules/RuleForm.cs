using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule as it is saved, all together.</summary>
public sealed class RuleForm : ICompositeForm
{
    public long ProjectId { get; set; }

    /// <summary>The Rule to change; null for a new one.</summary>
    public long? RuleId { get; set; }

    [ValidDisplayName(Refusal.MissingRuleName)]
    public string Name { get; set; } = string.Empty;

    public RuleTriggerForm Trigger { get; set; } = new();

    /// <summary>What the Rule does, in order.</summary>
    [MaxCount(Refusal.TooManyRuleActions, Rule.MAX_ACTIONS)]
    [NotEmpty(Refusal.IncompleteRule)]
    public List<RuleActionForm> Actions { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => [Trigger, .. Actions];

    /// <summary>The answers of a new Rule of the project with <paramref name="projectId" />, its trigger and its first action still to choose.</summary>
    public static RuleForm ForNew(long projectId) => new() { ProjectId = projectId, Actions = [new RuleActionForm()] };

    /// <summary>The content of <paramref name="rule" />, to be changed.</summary>
    public static RuleForm From(RuleView rule, long projectId) => new()
    {
        ProjectId = projectId,
        RuleId = rule.Id,
        Name = rule.Name,
        Trigger = RuleTriggerForm.From(rule.Trigger),
        Actions = rule.Actions.Select(RuleActionForm.From).ToList(),
    };

    /// <summary>Whether <paramref name="rule" /> has the name, trigger and actions of the form already.</summary>
    public bool IsAsSaved(RuleView rule) =>
        Name.Trim() == rule.Name && Trigger.ToTrigger() == rule.Trigger && Actions.Select(action => action.ToEffect()).SequenceEqual(rule.Actions.Select(effect => (RuleEffect?)effect));
}
