using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What one action of a <see cref="Rule" /> does to the task that started it. What it names may have been removed since.</summary>
/// <param name="SectionId">The section of a project, or of a person for their own Rule, to move to, or to put the task in that is added or made; null for none and for another kind.</param>
/// <param name="Status">The status to set; null for another kind.</param>
public readonly record struct RuleEffect(RuleActionKind Kind, long? SectionId, WorkStatus? Status)
{
    /// <summary>The longest comment as it is stored.</summary>
    public const int MAX_COMMENT_LENGTH = 2_000;

    /// <summary>The people a comment may mention by what they are to the task.</summary>
    public const RuleRoles MENTIONED_ROLES = RuleRoles.Assignee | RuleRoles.Requester | RuleRoles.SetOffBy;

    /// <summary>The people who may be made to follow by what they are to the task.</summary>
    public const RuleRoles FOLLOWING_ROLES = RuleRoles.Assignee | RuleRoles.Requester;

    /// <summary>The id of the person to assign to; null for another kind and for a team.</summary>
    public long? PersonId { get; init; }

    /// <summary>The id of the team whose Intake to send or Forward to; null for another kind and for a person.</summary>
    public long? TeamId { get; init; }

    /// <summary>The id of the Template role whose filler to assign to; null for another kind, for a person and for a team.</summary>
    public long? RoleId { get; init; }

    /// <summary>The comment to add or the question to ask, as Markdown; null for another kind.</summary>
    public string? Comment { get; init; }

    /// <summary>The people who are to follow; null for another kind and when none is named.</summary>
    public RulePeople? People { get; init; }

    /// <summary>The Template roles whose fillers are to follow; null for another kind and when none is named.</summary>
    public RulePeople? RolePeople { get; init; }

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; init; }

    /// <summary>The id of the Custom field to set or clear; null for another kind.</summary>
    public long? FieldId { get; init; }

    /// <summary>What the Custom field is set to; null for another kind.</summary>
    public FieldAnswer? Value { get; init; }

    /// <summary>The id of the Tag to add or remove; null for another kind.</summary>
    public long? TagId { get; init; }

    /// <summary>The date to set, move or clear; null for another kind.</summary>
    public RuleDate? Date { get; init; }

    /// <summary>The date of the task that <see cref="Day" /> is counted from; null for the day the Rule runs.</summary>
    public RuleDate? CountedFrom { get; init; }

    /// <summary>The day the date is set to; null for another kind.</summary>
    public RuleDay? Day { get; init; }

    /// <summary>The id of the project to add the task to or make one in; null for another kind.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The subtasks to add, or the one task to make; null for another kind.</summary>
    public RuleNewTasks? NewTasks { get; init; }

    /// <summary>The Expected deliverables to add; null for another kind.</summary>
    public RuleExpected? Expected { get; init; }

    /// <summary>Whether the effect names what its kind needs and nothing else.</summary>
    public bool IsComplete => Kind switch
    {
        RuleActionKind.MoveToSection or RuleActionKind.MoveToMySection => SectionId is not null && this == Of(Kind) with { SectionId = SectionId },
        RuleActionKind.SetStatus => Status is { } status && RuleStatuses.Settable.Contains(status) && this == Of(Kind) with { Status = status },
        RuleActionKind.Assign => new[] { PersonId, TeamId, RoleId }.Count(id => id is not null) == 1 && this == Of(Kind) with { PersonId = PersonId, TeamId = TeamId, RoleId = RoleId },
        RuleActionKind.AddComment => !string.IsNullOrWhiteSpace(Comment) && HasOnly(MENTIONED_ROLES) && this == Of(Kind) with { Comment = Comment, Roles = Roles },
        RuleActionKind.AddFollowers => (People is not null || RolePeople is not null || Roles != RuleRoles.None) && HasOnly(FOLLOWING_ROLES)
                                                                                                                 && this == Of(Kind) with { People = People, RolePeople = RolePeople, Roles = Roles },
        RuleActionKind.SetField => FieldId is not null && Value is { HasOnePart: true } && this == Of(Kind) with { FieldId = FieldId, Value = Value },
        RuleActionKind.ClearField => FieldId is not null && this == Of(Kind) with { FieldId = FieldId },
        RuleActionKind.AddTag or RuleActionKind.RemoveTag => TagId is not null && this == Of(Kind) with { TagId = TagId },
        RuleActionKind.SetDate => HasDayToSet && this == Of(Kind) with { Date = Date, CountedFrom = CountedFrom, Day = Day },
        RuleActionKind.ClearDate => Date is { } date && RuleDateExtensions.OF_TASK.Contains(date) && this == Of(Kind) with { Date = date },
        RuleActionKind.AddToProject => ProjectId is not null && this == Of(Kind) with { ProjectId = ProjectId, SectionId = SectionId },
        RuleActionKind.RemoveFromProject or RuleActionKind.MoveToRecent => this == Of(Kind),
        RuleActionKind.AddSubtasks => NewTasks is { IsComplete: true } && this == Of(Kind) with { NewTasks = NewTasks },
        RuleActionKind.AddExpected => Expected is { IsComplete: true } && this == Of(Kind) with { Expected = Expected },
        RuleActionKind.Forward => TeamId is not null && this == Of(Kind) with { TeamId = TeamId },
        RuleActionKind.AskRequester => !string.IsNullOrWhiteSpace(Comment) && this == Of(Kind) with { Comment = Comment },
        RuleActionKind.CreateTask => ProjectId is not null && NewTasks is { IsComplete: true, Tasks.Count: 1 }
                                                          && this == Of(Kind) with { ProjectId = ProjectId, SectionId = SectionId, NewTasks = NewTasks },
        _ => false,
    };

    /// <summary>The ids of the Template roles the effect names, each once.</summary>
    public IReadOnlyList<long> RoleIds =>
        (RolePeople?.Ids ?? []).Select(id => (long?)id).Concat(NewTasks?.Tasks.Select(task => task.RoleId) ?? [])
            .Concat(Expected?.Items.Select(item => item.Approver?.RoleId) ?? []).Prepend(RoleId).OfType<long>().Distinct().ToList();

    /// <summary>Whether a date and a day for it are named, and that day is not the date itself.</summary>
    private bool HasDayToSet => Date is { } date && RuleDateExtensions.OF_TASK.Contains(date) && (CountedFrom is not { } from || RuleDateExtensions.OF_TASK.Contains(from))
                                && Day is { IsValid: true } day && (CountedFrom != Date || day.Offset != 0);

    /// <summary>An effect of <paramref name="kind" /> that names nothing yet.</summary>
    public static RuleEffect Of(RuleActionKind kind) => new(kind, null, null);

    private bool HasOnly(RuleRoles allowed) => (Roles & ~allowed) == RuleRoles.None;
}
