using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule as it is saved, all together.</summary>
public sealed class RuleForm : RuleHolderFormBase, ICompositeForm
{
    /// <summary>The Rule to change; null for a new one.</summary>
    public long? RuleId { get; set; }

    [ValidDisplayName(Refusal.MissingRuleName)]
    public string Name { get; set; } = string.Empty;

    public RuleTriggerForm Trigger { get; set; } = new();

    /// <summary>The filter a task must pass for the Rule to run; null for none.</summary>
    public FilterGroup? Conditions { get; set; }

    /// <summary>Whether no condition of a filter that can be run misses what it compares with.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool HasCompleteConditions => Conditions is null || !RuleFilter.IsValid(Conditions) || RuleFilter.IsComplete(Conditions);

    /// <summary>Whether the Rule runs on subtasks too: those of the project's tasks, those that land in the Intake, or those on the person's My Tasks.</summary>
    public bool CanRunOnSubtasks { get; set; }

    /// <summary>Whether changes made by other Rules start the Rule too.</summary>
    public bool CanBeSetOffByRules { get; set; }

    /// <summary>The <see cref="RuleView.Version" /> the answers change; not asked for a new Rule.</summary>
    public int Version { get; set; }

    /// <summary>Whether every project the Rule adds tasks to is another than its own.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsAddingToOtherProjects => Actions.All(action => action.Kind != RuleActionKind.AddToProject || action.ProjectId is null || action.ProjectId != Holder.ProjectId);

    /// <summary>Whether what the Rule belongs to can have its trigger and its actions, those still to choose left out; the Rule of a person has no second action.</summary>
    [Complete(Refusal.RuleStepNotAllowed)]
    public bool HasOnlyOwnSteps => (Trigger.ToTrigger() is not { } trigger || Holder.CanStartOn(trigger)) && Actions.All(action => action.ToEffect() is not { } effect || Holder.CanDo(effect))
                                                                                                                      && (!Holder.IsPerson || Actions.Count <= 1);

    /// <summary>What the Rule does, in order.</summary>
    [MaxCount(Refusal.TooManyRuleActions, Rule.MAX_ACTIONS)]
    [NotEmpty(Refusal.IncompleteRule)]
    public List<RuleActionForm> Actions { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => [Trigger, .. Actions, .. Actions.SelectMany(action => action.NewTasks)];

    /// <summary>The answers of a new Rule of <paramref name="holder" />, its trigger and its first action still to choose.</summary>
    public static RuleForm ForNew(RuleHolder holder) => new() { Holder = holder, Actions = [new RuleActionForm()] };

    /// <summary>The content of <paramref name="rule" /> of <paramref name="holder" />, to be changed.</summary>
    public static RuleForm From(RuleView rule, RuleHolder holder) => new()
    {
        Holder = holder,
        RuleId = rule.Id,
        Name = rule.Name,
        Trigger = RuleTriggerForm.From(rule.Trigger),
        Conditions = rule.Conditions?.Copy(),
        CanRunOnSubtasks = rule.CanRunOnSubtasks,
        CanBeSetOffByRules = rule.CanBeSetOffByRules,
        Version = rule.Version,
        Actions = rule.Actions.Select(RuleActionForm.From).ToList(),
    };

    /// <summary>Takes from <paramref name="rule" />, which <see cref="IsAsSaved" /> holds for, which save it is and what the server says of the conditions; the people chosen are saved.</summary>
    public void TakeOver(RuleView rule)
    {
        Version = rule.Version;
        foreach (RuleActionForm action in Actions)
        {
            action.IsPersonChosen = false;
            action.NewTasks.ForEach(task => task.IsPersonChosen = false);
        }

        if (Conditions is null || rule.Conditions is null)
            return;

        foreach ((FilterCondition mine, FilterCondition saved) in Conditions.AllConditions().Zip(rule.Conditions.AllConditions()))
        {
            (mine.FieldId, mine.OptionIds) = (saved.FieldId, saved.Copy().OptionIds);
            (mine.IsUnavailable, mine.GoneOptions) = (saved.IsUnavailable, saved.GoneOptions);
        }
    }

    /// <summary>The ids of the people chosen, since the Rule was read, to be assigned tasks.</summary>
    public IReadOnlyCollection<long> ChosenPersonIds() =>
        Actions.Where(action => action.IsPersonChosen).Select(action => action.PersonId)
            .Concat(Actions.SelectMany(action => action.NewTasks).Where(task => task.IsPersonChosen).Select(task => task.PersonId)).OfType<long>().ToHashSet();

    /// <summary>The ids of the people that the trigger, the conditions and the actions name, each once, those a comment mentions left out.</summary>
    public long[] NamedPersonIds() =>
    [
        .. Actions.SelectMany(action => action.NewTasks.Select(task => task.PersonId).Prepend(action.PersonId)).Prepend(Trigger.PersonId).OfType<long>()
            .Concat(Actions.SelectMany(action => action.FollowerIds)).Concat(Conditions?.NamedIds(FilterValueType.Person) ?? []).Distinct(),
    ];

    /// <summary>Whether <paramref name="rule" /> does what the form says already, under its name.</summary>
    public bool IsAsSaved(RuleView rule) =>
        Name.Trim() == rule.Name && Trigger.ToTrigger() == rule.Trigger && RuleFilter.IsSame(Conditions, rule.Conditions)
        && (CanRunOnSubtasks, CanBeSetOffByRules) == (rule.CanRunOnSubtasks, rule.CanBeSetOffByRules)
        && Actions.Select(action => action.ToEffect()).SequenceEqual(rule.Actions.Select(effect => (RuleEffect?)effect));
}
