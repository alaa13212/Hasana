using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>The ready Rules, filled in for a project or an Intake.</summary>
public static class RuleExampleForms
{
    private static readonly IReadOnlyList<RuleExample> PROJECT_EXAMPLES = [RuleExample.FinishedWork, RuleExample.StartDate, RuleExample.NewWork];
    private static readonly IReadOnlyList<RuleExample> INTAKE_EXAMPLES = [RuleExample.FormWork, RuleExample.AskForDate, RuleExample.LongWait];

    /// <summary>The ready Rules offered to <paramref name="holder" />, in the order they are listed.</summary>
    public static IReadOnlyList<RuleExample> OfferedTo(RuleHolder holder) => holder.IsIntake ? INTAKE_EXAMPLES : PROJECT_EXAMPLES;

    /// <summary>The answers of <paramref name="example" /> for <paramref name="place" />, without a name, a person it needs, and a section where the project has none, left to choose.</summary>
    public static RuleForm Of(RuleExample example, RulePlace place)
    {
        RuleForm form = new() { ProjectId = place.Holder.ProjectId ?? 0, TeamId = place.Holder.TeamId };
        switch (example)
        {
            case RuleExample.FinishedWork:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.MovedToSection, Choice = RuleTriggerChoice.Chosen, SectionId = place.Sections.LastOrDefault()?.Id };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.SetStatus, Status = WorkStatus.Done }];
                break;
            case RuleExample.StartDate:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.DateComing, Date = RuleDate.Start, Day = RuleDay.ON_THE_DATE };
                form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.ToDo)] }] };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.SetStatus, Status = WorkStatus.InProgress }];
                break;
            case RuleExample.NewWork:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.AddedToProject };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.MoveToSection, SectionId = place.Sections.FirstOrDefault()?.Id }];
                break;
            case RuleExample.FormWork:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.ByForm };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.Assign }];
                break;
            case RuleExample.AskForDate:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake };
                form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.RequestedDate, Operator = FilterOperator.IsEmpty }] };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.AskRequester, Comment = place.Question }];
                break;
            case RuleExample.LongWait:
                form.Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.TriageTargetPassed };
                form.Actions = [new RuleActionForm { Kind = RuleActionKind.Assign }];
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(example));
        }

        return form;
    }
}
