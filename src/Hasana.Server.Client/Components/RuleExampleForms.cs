using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>The ready Rules, filled in for a project.</summary>
public static class RuleExampleForms
{
    /// <summary>The answers of <paramref name="example" /> for <paramref name="place" />, without a name, a section it needs left to choose where the project has none.</summary>
    public static RuleForm Of(RuleExample example, RulePlace place)
    {
        RuleForm form = new() { ProjectId = place.ProjectId };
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
            default:
                throw new ArgumentOutOfRangeException(nameof(example));
        }

        return form;
    }
}
