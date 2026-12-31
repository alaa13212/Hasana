using System.Text.Json.Serialization;

namespace Hasana.Domain.Rules;

/// <summary>
///     What a <see cref="Rule" /> belongs to, one of the three: the project with <paramref name="ProjectId" />, the Intake of the team with <paramref name="TeamId" /> or the My Tasks of the person with
///     <paramref name="PersonId" />.
/// </summary>
public readonly record struct RuleHolder(long? ProjectId, long? TeamId, long? PersonId)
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
        RuleActionKind.AddTag, RuleActionKind.RemoveTag, RuleActionKind.SetDate, RuleActionKind.ClearDate, RuleActionKind.AddToProject, RuleActionKind.AddExpected,
    ];

    /// <summary>What a Rule of a person can do, one of them.</summary>
    public static readonly IReadOnlyList<RuleActionKind> PERSON_ACTIONS = [RuleActionKind.MoveToMySection, RuleActionKind.MoveToRecent];

    /// <summary>What a Rule of a project can do.</summary>
    public static readonly IReadOnlyList<RuleActionKind> PROJECT_ACTIONS =
        Enum.GetValues<RuleActionKind>().Except([RuleActionKind.Forward, RuleActionKind.AskRequester, .. PERSON_ACTIONS]).ToList();

    [JsonIgnore]
    public bool IsProject => ProjectId is not null;

    [JsonIgnore]
    public bool IsIntake => TeamId is not null;

    [JsonIgnore]
    public bool IsPerson => PersonId is not null;

    /// <summary>The project with <paramref name="projectId" />.</summary>
    public static RuleHolder OfProject(long projectId) => new(projectId, null, null);

    /// <summary>The Intake of the team with <paramref name="teamId" />.</summary>
    public static RuleHolder OfIntake(long teamId) => new(null, teamId, null);

    /// <summary>The My Tasks of the person with <paramref name="personId" />.</summary>
    public static RuleHolder OfPerson(long personId) => new(null, null, personId);

    /// <summary>What the Rules belong to, for the log.</summary>
    public override string ToString() => this switch
    {
        { IsIntake: true } => $"the Intake of team {TeamId}",
        { IsPerson: true } => $"the My Tasks of person {PersonId}",
        _ => $"project {ProjectId}",
    };

    /// <summary>Whether a Rule of this can be started by <paramref name="trigger" />.</summary>
    public bool CanStartOn(RuleTrigger trigger) => trigger.Kind switch
    {
        RuleTriggerKind.LandedInIntake => IsIntake ? LANDINGS.Contains(trigger.Choice) : IsProject && trigger.Choice is RuleTriggerChoice.Any or RuleTriggerChoice.Chosen,
        RuleTriggerKind.NewlyMine or RuleTriggerKind.BackToMe => IsPerson,
        RuleTriggerKind.TriageTargetPassed => IsIntake,
        RuleTriggerKind.FieldChanged or RuleTriggerKind.TagAdded or RuleTriggerKind.TagRemoved => true,
        RuleTriggerKind.StatusSet => !IsIntake,
        RuleTriggerKind.DateChanged => trigger.Date != RuleDate.ReviewDue && (!IsIntake || trigger.Date == RuleDate.Requested),
        RuleTriggerKind.DateComing => IsPerson ? trigger.Date is RuleDate.Due or RuleDate.ReviewDue : IsProject && trigger.Date != RuleDate.ReviewDue,
        _ => IsProject,
    };

    /// <summary>Whether a Rule of this can do <paramref name="effect" />: an Intake assigns to people only.</summary>
    public bool CanDo(RuleEffect effect) => this switch
    {
        { IsIntake: true } => INTAKE_ACTIONS.Contains(effect.Kind) && (effect.Kind != RuleActionKind.Assign || effect is { TeamId: null, RoleId: null }),
        { IsPerson: true } => PERSON_ACTIONS.Contains(effect.Kind),
        _ => PROJECT_ACTIONS.Contains(effect.Kind),
    };
}
