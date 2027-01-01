using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>Where the filter menu lists a field and the icon that stands for it.</summary>
public readonly record struct FilterFieldLook(FilterFieldGroup Group, IconName Icon)
{
    /// <summary>The look of <paramref name="option" />.</summary>
    public static FilterFieldLook Of(FilterFieldOption option) => option.Field switch
    {
        FilterField.Assignee => new(FilterFieldGroup.Common, IconName.Person),
        FilterField.Status => new(FilterFieldGroup.Common, IconName.Check),
        FilterField.DueDate => new(FilterFieldGroup.Common, IconName.Calendar),
        FilterField.Late => new(FilterFieldGroup.Common, IconName.Clock),
        FilterField.Tag => new(FilterFieldGroup.Common, IconName.Bookmark),
        FilterField.Section => new(FilterFieldGroup.Common, IconName.LayoutList),
        FilterField.Project => new(FilterFieldGroup.Common, IconName.Projects),
        FilterField.AssigneeTeam or FilterField.ProjectTeam => new(FilterFieldGroup.People, IconName.Teams),
        FilterField.Requester or FilterField.Follower or FilterField.WhoMustAct or FilterField.ProjectOwner => new(FilterFieldGroup.People, IconName.Person),
        FilterField.Intake => new(FilterFieldGroup.People, IconName.Inbox),
        FilterField.StartDate or FilterField.RequestedDate or FilterField.CreatedOn or FilterField.CompletedOn or FilterField.OriginalDueDate or FilterField.DueVersusRequested => new(FilterFieldGroup.Dates, IconName.Calendar),
        FilterField.PushCount or FilterField.ShiftPushCount => new(FilterFieldGroup.Dates, IconName.Repeat),
        FilterField.ProjectStartDate or FilterField.TargetFinish => new(FilterFieldGroup.Dates, IconName.Calendar),
        FilterField.ReviewState or FilterField.Reviewer or FilterField.RoundCount or FilterField.ReviewWaitDays or FilterField.StaleApprovals => new(FilterFieldGroup.Reviews, IconName.Checks),
        FilterField.ExpectedDeliverables => new(FilterFieldGroup.Reviews, IconName.Box),
        FilterField.CustomField => new(FilterFieldGroup.Custom, IconOf(option.CustomKind)),
        FilterField.Name or FilterField.Description or FilterField.ProjectName => new(FilterFieldGroup.Details, IconName.LetterCase),
        FilterField.Milestone => new(FilterFieldGroup.Details, IconName.Milestone),
        FilterField.Repeats => new(FilterFieldGroup.Details, IconName.Repeat),
        FilterField.Blocked or FilterField.Blocking => new(FilterFieldGroup.Details, IconName.Pause),
        FilterField.RelatedTo => new(FilterFieldGroup.Details, IconName.Link),
        FilterField.Form => new(FilterFieldGroup.Details, IconName.File),
        FilterField.ProjectLate => new(FilterFieldGroup.Details, IconName.Clock),
        FilterField.ProjectCompleted => new(FilterFieldGroup.Details, IconName.Check),
        FilterField.ProjectStatus => new(FilterFieldGroup.Details, IconName.Flag),
        _ => new(FilterFieldGroup.Details, IconName.Exchange),
    };

    private static IconName IconOf(CustomFieldKind? kind) => kind switch
    {
        CustomFieldKind.Dropdown => IconName.BulletList,
        CustomFieldKind.Date => IconName.Calendar,
        CustomFieldKind.Duration => IconName.Clock,
        _ => IconName.LetterCase,
    };
}
