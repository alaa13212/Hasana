using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.ProjectTemplates;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Has Forms and Rules that are carried between projects and project templates name what is where they go.</summary>
internal static class SetupIdExtensions
{
    /// <summary>Has <paramref name="rule" /> name everything as <paramref name="ids" /> say, and whoever fills each Template role in its place; a role that nobody there can stand in for stays named.</summary>
    public static void Follow(this RuleForm rule, SetupIds ids)
    {
        rule.ProjectId = ids.ToId;
        RuleTriggerForm trigger = rule.Trigger;
        (trigger.SectionId, trigger.FieldId, trigger.OptionId) = (ids.SectionOf(trigger.SectionId), ids.FieldOf(trigger.FieldId), ids.OptionOf(trigger.OptionId));
        trigger.FormId = trigger.FormId is { } formId ? ids.FormOf(formId) : null;
        trigger.Fill(ids);
        foreach (FilterCondition condition in rule.Conditions?.AllConditions() ?? [])
            condition.Follow(ids);

        foreach (RuleActionForm action in rule.Actions)
        {
            if (action.ProjectId is null || action.ProjectId == ids.FromId)
                action.SectionId = ids.SectionOf(action.SectionId);

            (action.ProjectId, action.FieldId, action.OptionId) = (ids.RuleProjectOf(action.ProjectId), ids.FieldOf(action.FieldId), ids.OptionOf(action.OptionId));
            action.Fill(ids);
        }
    }

    /// <summary>
    ///     Has <paramref name="form" /> name everything as <paramref name="ids" /> say, as a new Form: an answer whose Custom field did not come along fills nothing, a Tag or section that did not is
    ///     not named, and a Template role becomes the team that fills it, or nobody.
    /// </summary>
    public static void Follow(this FormContentForm form, SetupIds ids)
    {
        if (form.Target.RoleId is { } roleId)
            form.Target = ids.FillOf(roleId).TeamId is { } teamId ? new FormTarget(teamId) : FormTarget.NOBODY;

        form.SectionId = Kept(ids.Sections, form.SectionId);
        if (ids.Sections.Count == 0)
            form.PickSectionBy(null);

        foreach (FormQuestionForm question in form.Questions)
        {
            question.Id = null;
            question.Options = question.Options.Select(option => option with
            {
                Id = null,
                FieldOptionId = Kept(ids.Options, option.FieldOptionId),
                SectionId = Kept(ids.Sections, option.SectionId),
                TagId = option.TagId is { } tagId && ids.TagIds.Contains(tagId) ? tagId : null,
            }).ToList();
            if (question.CustomFieldId is null)
                continue;

            question.CustomFieldId = Kept(ids.Fields, question.CustomFieldId);
            if (question.CustomFieldId is null)
                question.Fill(FormAnswerPlace.Unlinked);
        }
    }

    private static long? Kept(IReadOnlyDictionary<long, long> ids, long? id) => id is { } named && ids.TryGetValue(named, out long kept) ? kept : null;

    private static void Follow(this FilterCondition condition, SetupIds ids)
    {
        if (condition.Field == FilterField.CustomField)
        {
            condition.FieldId = ids.FieldOf(condition.FieldId);
            condition.OptionIds = condition.OptionIds?.ToDictionary(option => option.Key, option => ids.OptionOf(option.Value)!.Value);
            return;
        }

        FilterValueType type = FilterFields.ShapeOf(condition).ValueType;
        if (type is FilterValueType.Person or FilterValueType.Team)
            condition.Values = condition.Values.Select(value => FillerOf(value)?.ToInvariantString() ?? value).Distinct().ToList();

        Func<long, long>? follow = type switch
        {
            FilterValueType.Section => id => ids.SectionOf(id)!.Value,
            FilterValueType.Project => ids.ProjectOf,
            FilterValueType.Form => ids.FormOf,
            _ => null,
        };
        if (follow is not null)
            condition.RenameIds(follow);
        return;

        long? FillerOf(string value)
        {
            TemplateRoleFill? fill = FilterValues.RoleIdOf(value) is { } roleId ? ids.FillOf(roleId) : null;
            return type == FilterValueType.Person ? fill?.PersonId : fill?.TeamId;
        }
    }

    /// <summary>Has <paramref name="trigger" /> wait for the person or team that fills its Template role, in the way that suits them.</summary>
    private static void Fill(this RuleTriggerForm trigger, SetupIds ids)
    {
        if (trigger.RoleId is not { } roleId || ids.FillOf(roleId) is not { IsFilled: true } fill)
            return;

        (trigger.PersonId, trigger.TeamId, trigger.RoleId) = (fill.PersonId, fill.TeamId, null);
        if (fill.PersonId is not null)
            trigger.Kind = RuleTriggerKind.AssignedToPerson;
        else if (trigger.Kind == RuleTriggerKind.AssignedToPerson)
            trigger.Kind = RuleTriggerKind.AssignedToTeam;
    }

    private static void Fill(this RuleActionForm action, SetupIds ids)
    {
        if (action.RoleId is { } roleId && ids.FillOf(roleId) is { IsFilled: true } fill)
            (action.PersonId, action.TeamId, action.RoleId) = (fill.PersonId, fill.TeamId, null);

        foreach (RuleNewTaskForm task in action.NewTasks)
        {
            if (task.RoleId is { } assigneeRoleId && ids.FillOf(assigneeRoleId) is { IsFilled: true } assignee)
                (task.PersonId, task.TeamId, task.RoleId) = (assignee.PersonId, assignee.TeamId, null);
        }

        List<TemplateRoleFill> followers = action.FollowerRoleIds.Select(ids.FillOf).Where(follower => follower.PersonId is not null).ToList();
        action.FollowerRoleIds = action.FollowerRoleIds.Except(followers.Select(follower => follower.RoleId)).ToList();
        action.FollowerIds = action.FollowerIds.Union(followers.Select(follower => follower.PersonId!.Value)).ToList();
    }
}
