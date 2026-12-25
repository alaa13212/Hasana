using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What starts a Rule, as it is chosen.</summary>
public sealed class RuleTriggerForm : RuleStepFormBase
{
    /// <summary>What happens to the task; null until it is chosen.</summary>
    public RuleTriggerKind? Kind { get; set; }

    public RuleTriggerChoice Choice { get; set; }

    /// <summary>The id of the Form chosen; null for any or none yet.</summary>
    public long? FormId { get; set; }

    /// <summary>Whether nothing is left to choose.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsComplete => ToTrigger() is { IsComplete: true };

    /// <summary>Chooses what happens to the task, with nothing named yet but the Due date for a trigger about a date.</summary>
    public void Start(RuleTriggerKind kind, RuleTriggerChoice choice)
    {
        (Kind, Choice) = (kind, choice);
        (SectionId, Status, PersonId, TeamId, RoleId, FieldId, OptionId, TagId, FormId) = (null, null, null, null, null, null, null, null, null);
        Date = kind is RuleTriggerKind.DateChanged or RuleTriggerKind.DateComing ? RuleDate.Due : null;
        Day = kind == RuleTriggerKind.DateComing ? RuleDay.ON_THE_DATE : null;
    }

    /// <summary>The trigger as chosen; null until its kind is.</summary>
    public RuleTrigger? ToTrigger() => Kind is { } kind
        ? new RuleTrigger(kind, Choice, SectionId, Status) { PersonId = PersonId, TeamId = TeamId, RoleId = RoleId, FieldId = FieldId, OptionId = OptionId, TagId = TagId, FormId = FormId, Date = Date, Day = Day }
        : null;

    /// <summary>The answers of <paramref name="trigger" />, to be changed.</summary>
    public static RuleTriggerForm From(RuleTrigger trigger) => new()
    {
        Kind = trigger.Kind,
        Choice = trigger.Choice,
        SectionId = trigger.SectionId,
        Status = trigger.Status,
        PersonId = trigger.PersonId,
        TeamId = trigger.TeamId,
        RoleId = trigger.RoleId,
        FieldId = trigger.FieldId,
        OptionId = trigger.OptionId,
        TagId = trigger.TagId,
        FormId = trigger.FormId,
        Date = trigger.Date,
        Day = trigger.Day,
    };
}
