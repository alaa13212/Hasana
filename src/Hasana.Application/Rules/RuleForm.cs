using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule as it is saved, all together.</summary>
public sealed class RuleForm : RuleHolderFormBase, IRuleTaskBounds, ICompositeForm, IRuleSteps<RuleActionForm, RuleBranchForm>, IConditionedForm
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
    public bool IsAddingToOtherProjects => this.ActionsInside().All(action => action.Kind != RuleActionKind.AddToProject || action.ProjectId is null || action.ProjectId != Holder.ProjectId);

    /// <summary>Whether what the Rule belongs to can have its trigger and its actions, those still to choose left out; each list of the Rule of a person has one action or Branches and no more.</summary>
    [Complete(Refusal.RuleStepNotAllowed)]
    public bool HasOnlyOwnSteps => (Trigger.ToTrigger() is not { } trigger || Holder.CanStartOn(trigger)) && AllActions.All(action => action.ToEffect() is not { } effect || Holder.CanDo(effect))
                                                                                                                      && (!Holder.IsPerson || Lists.All(list => list.Actions.Count + Math.Min(list.Branches.Count, 1) <= 1));

    /// <summary>What the Rule does, in order.</summary>
    public List<RuleActionForm> Actions { get; set; } = new();

    /// <summary>The Branches the actions end in, in the order they are tried; empty for none.</summary>
    public List<RuleBranchForm> Branches { get; set; } = new();

    /// <summary>Whether no set of Branches is larger than one may be.</summary>
    [Complete(Refusal.TooManyRuleBranches)]
    public bool HasRoomForBranches => Lists.All(list => list.Branches.Count <= RuleBranches.MAX_IN_SET);

    /// <summary>Whether no Branch is deeper within others than it may be.</summary>
    [Complete(Refusal.RuleBranchesTooDeep)]
    public bool HasBranchesWithinLevels => this.LevelsInside() <= RuleBranches.MAX_LEVELS;

    /// <summary>Whether each set of Branches begins with one that has conditions, and has Otherwise only as its last.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool HasOtherwiseLast => Lists.All(list => list.Branches.Index().All(branch => !branch.Item.IsOtherwise || branch.Index > 0 && branch.Index == list.Branches.Count - 1));

    /// <summary>What the Rule does, the actions of its Branches included, read from the top.</summary>
    [JsonIgnore]
    [MaxCount(Refusal.TooManyRuleActions, Rule.MAX_ACTIONS)]
    [NotEmpty(Refusal.IncompleteRule)]
    public IReadOnlyList<RuleActionForm> AllActions => this.ActionsInside().ToList();

    IReadOnlyList<RuleActionForm> IRuleSteps<RuleActionForm, RuleBranchForm>.Actions => Actions;

    IReadOnlyList<RuleBranchForm> IRuleSteps<RuleActionForm, RuleBranchForm>.Branches => Branches;

    IEnumerable<object> ICompositeForm.Parts => [Trigger, .. AllActions, .. AllActions.SelectMany(action => action.NewTasks), .. AllActions.SelectMany(action => action.Expected), .. this.BranchesInside()];

    /// <summary>The Rule itself and each of its Branches.</summary>
    private IEnumerable<IRuleSteps<RuleActionForm, RuleBranchForm>> Lists => this.BranchesInside().Prepend<IRuleSteps<RuleActionForm, RuleBranchForm>>(this);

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
        Branches = rule.Branches.Select(RuleBranchForm.From).ToList(),
    };

    /// <summary>Takes from <paramref name="rule" />, which <see cref="IsAsSaved" /> holds for, which save it is and what the server says of the conditions; the people chosen are saved.</summary>
    public void TakeOver(RuleView rule)
    {
        Version = rule.Version;
        foreach (RuleActionForm action in AllActions)
        {
            action.IsPersonChosen = false;
            action.NewTasks.ForEach(task => task.IsPersonChosen = false);
        }

        TakeOver(Conditions, rule.Conditions);
        foreach ((RuleBranchForm mine, RuleBranchView saved) in this.BranchesInside().Zip(rule.BranchesInside()))
        {
            (mine.Id, mine.CopyOf) = (saved.Id, null);
            TakeOver(mine.Conditions, saved.Conditions);
        }
    }

    /// <summary>A copy of the conditions of the Rule and of each Branch, read from the top; null where there are none.</summary>
    public IReadOnlyList<FilterGroup?> CopyConditions() => ConditionedParts().Select(part => part.Conditions?.Copy()).ToList();

    /// <summary>Puts back copies of <paramref name="conditions" />, which <see cref="CopyConditions" /> gave.</summary>
    public void PutBackConditions(IReadOnlyList<FilterGroup?> conditions)
    {
        foreach ((IConditionedForm part, FilterGroup? kept) in ConditionedParts().Zip(conditions))
            part.Conditions = kept?.Copy();
    }

    /// <summary>The filters of the Rule and of its Branches, read from the top.</summary>
    public IReadOnlyList<FilterGroup> AllConditions() => ConditionedParts().Select(part => part.Conditions).OfType<FilterGroup>().ToList();

    /// <summary>The filters that ask something none of <paramref name="saved" /> asks.</summary>
    public IReadOnlyList<FilterGroup> ConditionsBut(IReadOnlyList<FilterGroup> saved) => AllConditions().Where(conditions => !saved.Any(kept => RuleFilter.IsSame(conditions, kept))).ToList();

    /// <summary>The Rule itself and each of its Branches.</summary>
    public IEnumerable<IConditionedForm> ConditionedParts() => this.BranchesInside().Prepend<IConditionedForm>(this);

    /// <summary>What two states of the Rule have the same of when they are about the same tasks, send each the same way and expect the same of it: all but the name, the trigger and the other actions.</summary>
    public string RouteKey() => string.Join('\n',
    [
        $"{CanRunOnSubtasks} {CanBeSetOffByRules}",
        .. ConditionedParts().Select(KeyOf),
        .. AllActions.Index().Where(action => action.Item.Expected.Count > 0).Select(action => $"{action.Index} {JsonSerializer.Serialize(action.Item.Expected.Select(item => item.ToValues()))}"),
    ]);

    /// <summary>The Expected deliverables each complete action on the way through the Branches with <paramref name="takenIds" /> adds, with its place in the whole Rule, counting from 1.</summary>
    public IReadOnlyList<(int Position, RuleExpected Expected)> ExpectedOnRoute(IReadOnlySet<Guid> takenIds)
    {
        HashSet<RuleActionForm> run = [.. Actions, .. this.BranchesInside().Where(branch => takenIds.Contains(branch.Id)).SelectMany(branch => branch.Actions)];
        return AllActions.Index().Where(action => run.Contains(action.Item)).SelectMany(action =>
            action.Item.ToEffect() is { IsComplete: true, Expected: { } expected } ? new[] { (action.Index + 1, expected) } : []).ToList();
    }

    /// <summary>The ids of the people chosen, since the Rule was read, to be assigned tasks.</summary>
    public IReadOnlyCollection<long> ChosenPersonIds() =>
        AllActions.Where(action => action.IsPersonChosen).Select(action => action.PersonId)
            .Concat(AllActions.SelectMany(action => action.NewTasks).Where(task => task.IsPersonChosen).Select(task => task.PersonId)).OfType<long>().ToHashSet();

    /// <summary>The ids of the people that the trigger, the conditions and the actions name, each once, those a comment mentions left out.</summary>
    public long[] NamedPersonIds() =>
    [
        .. AllActions.SelectMany(action => action.NewTasks.Select(task => task.PersonId).Prepend(action.PersonId)).Prepend(Trigger.PersonId).OfType<long>()
            .Concat(AllActions.SelectMany(action => action.FollowerIds)).Concat(AllActions.SelectMany(action => action.Expected).Select(item => item.Approver?.PersonId).OfType<long>())
            .Concat(AllConditions().SelectMany(conditions => conditions.NamedIds(FilterValueType.Person))).Distinct(),
    ];

    /// <summary>Whether <paramref name="rule" /> does what the form says already, under its name.</summary>
    public bool IsAsSaved(RuleView rule) =>
        Name.Trim() == rule.Name && Trigger.ToTrigger() == rule.Trigger && RuleFilter.IsSame(Conditions, rule.Conditions)
        && (CanRunOnSubtasks, CanBeSetOffByRules) == (rule.CanRunOnSubtasks, rule.CanBeSetOffByRules)
        && this.IsDoingAs(rule);

    /// <summary>What <paramref name="part" /> adds to <see cref="RouteKey" />.</summary>
    private static string KeyOf(IConditionedForm part)
    {
        RuleBranchForm? branch = part as RuleBranchForm;
        int hidden = part.Conditions?.AllConditions().Count(condition => condition.IsHidden) ?? 0;
        return $"{part.BranchId} {branch?.IsOtherwise} {branch?.Branches.Count} {part.HasCompleteConditions} {hidden} {FilterAddress.Write(part.Conditions)}";
    }

    /// <summary>Has <paramref name="mine" /> keep what the server says of <paramref name="kept" />, which asks the same.</summary>
    private static void TakeOver(FilterGroup? mine, FilterGroup? kept)
    {
        foreach ((FilterCondition condition, FilterCondition saved) in (mine?.AllConditions() ?? []).Zip(kept?.AllConditions() ?? []))
        {
            (condition.FieldId, condition.OptionIds) = (saved.FieldId, saved.Copy().OptionIds);
            (condition.IsUnavailable, condition.GoneOptions) = (saved.IsUnavailable, saved.GoneOptions);
        }
    }
}
