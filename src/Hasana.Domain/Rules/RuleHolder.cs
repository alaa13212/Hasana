using System.Text.Json.Serialization;

namespace Hasana.Domain.Rules;

/// <summary>What a <see cref="Rule" /> belongs to: the project with <paramref name="ProjectId" /> or the Intake of the team with <paramref name="TeamId" />, one of the two.</summary>
public readonly record struct RuleHolder(long? ProjectId, long? TeamId)
{
    /// <summary>The ways a task can land in an Intake, every one of them first.</summary>
    public static readonly IReadOnlyList<RuleTriggerChoice> LANDINGS =
    [
        RuleTriggerChoice.Any, RuleTriggerChoice.Assigned, RuleTriggerChoice.ByForm, RuleTriggerChoice.Forwarded, RuleTriggerChoice.HandedOff, RuleTriggerChoice.Returned,
    ];

    /// <summary>What a Rule of an Intake can do.</summary>
    public static readonly IReadOnlyList<RuleActionKind> INTAKE_ACTIONS =
    [
        RuleActionKind.Assign, RuleActionKind.Forward, RuleActionKind.AddFollowers, RuleActionKind.AskRequester, RuleActionKind.AddComment, RuleActionKind.SetField, RuleActionKind.ClearField,
        RuleActionKind.AddTag, RuleActionKind.RemoveTag, RuleActionKind.SetDate, RuleActionKind.ClearDate, RuleActionKind.AddToProject,
    ];

    /// <summary>What a Rule of a project can do.</summary>
    public static readonly IReadOnlyList<RuleActionKind> PROJECT_ACTIONS = Enum.GetValues<RuleActionKind>().Except([RuleActionKind.Forward, RuleActionKind.AskRequester]).ToList();

    [JsonIgnore]
    public bool IsIntake => TeamId is not null;

    /// <summary>The project with <paramref name="projectId" />.</summary>
    public static RuleHolder OfProject(long projectId) => new(projectId, null);

    /// <summary>The Intake of the team with <paramref name="teamId" />.</summary>
    public static RuleHolder OfIntake(long teamId) => new(null, teamId);

    /// <summary>What the Rules belong to, for the log.</summary>
    public override string ToString() => IsIntake ? $"the Intake of team {TeamId}" : $"project {ProjectId}";

    /// <summary>Whether a Rule of this can be started by <paramref name="trigger" />.</summary>
    public bool CanStartOn(RuleTrigger trigger) => trigger.Kind switch
    {
        RuleTriggerKind.LandedInIntake => IsIntake ? LANDINGS.Contains(trigger.Choice) : trigger.Choice is RuleTriggerChoice.Any or RuleTriggerChoice.Chosen,
        RuleTriggerKind.TriageTargetPassed => IsIntake,
        RuleTriggerKind.FieldChanged or RuleTriggerKind.TagAdded or RuleTriggerKind.TagRemoved => true,
        RuleTriggerKind.DateChanged => !IsIntake || trigger.Date == RuleDate.Requested,
        _ => !IsIntake,
    };

    /// <summary>Whether a Rule of this can do <paramref name="effect" />: an Intake assigns to people only.</summary>
    public bool CanDo(RuleEffect effect) =>
        IsIntake ? INTAKE_ACTIONS.Contains(effect.Kind) && (effect.Kind != RuleActionKind.Assign || effect is { TeamId: null, RoleId: null }) : effect.Kind is not (RuleActionKind.Forward or RuleActionKind.AskRequester);
}
