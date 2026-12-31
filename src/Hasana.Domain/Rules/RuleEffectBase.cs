using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What an action does, at its place in a Rule. It keeps the ids of what it names once that is removed.</summary>
public abstract class RuleEffectBase
{
    /// <summary>Where the action stands in the whole Rule read from the top, Branches included, counting from 1.</summary>
    public int Position { get; set; }

    public RuleActionKind Kind { get; private set; }

    /// <summary>The id of the section of a project, or of a person for their own Rule, to move to, or to put the task in that is added or made; null for none and for another kind.</summary>
    public long? SectionId { get; private set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; private set; }

    /// <summary>The id of the person to assign to; null for another kind and for a team.</summary>
    public long? PersonId { get; private set; }

    /// <summary>The id of the team whose Intake to send or Forward to; null for another kind and for a person.</summary>
    public long? TeamId { get; private set; }

    /// <summary>The id of the Template role whose filler to assign to; null for another kind, for a person and for a team.</summary>
    public long? RoleId { get; private set; }

    /// <summary>The comment to add or the question to ask, as Markdown; null for another kind.</summary>
    [StringLength(RuleEffect.MAX_COMMENT_LENGTH)]
    public string? Comment { get; private set; }

    /// <summary>The ids of the people who are to follow; empty for another kind.</summary>
    public long[] FollowerIds { get; private set; } = [];

    /// <summary>The ids of the Template roles whose fillers are to follow; empty for another kind.</summary>
    public long[] FollowerRoleIds { get; private set; } = [];

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; private set; }

    /// <summary>The id of the Custom field to set or clear; null for another kind.</summary>
    public long? FieldId { get; private set; }

    /// <summary>The text a Text field is set to; null for another.</summary>
    [StringLength(CustomField.MAX_TEXT_LENGTH)]
    public string? FieldText { get; private set; }

    /// <summary>The number a Number field is set to; null for another.</summary>
    public decimal? FieldNumber { get; private set; }

    /// <summary>The day a Date field is set to; null for another.</summary>
    public DateOnly? FieldDate { get; private set; }

    /// <summary>The length in seconds a Duration field is set to; null for another.</summary>
    public int? FieldSeconds { get; private set; }

    /// <summary>The id of the option a Dropdown field is set to; null for another.</summary>
    public long? OptionId { get; private set; }

    /// <summary>The id of the Tag to add or remove; null for another kind.</summary>
    public long? TagId { get; private set; }

    /// <summary>The date to set, move or clear; null for another kind.</summary>
    public RuleDate? Date { get; private set; }

    /// <summary>The date of the task that <see cref="DayOffset" /> is counted from; null for the day the Rule runs.</summary>
    public RuleDate? CountedFrom { get; private set; }

    /// <summary>How many days after what it is counted from the date is set to, below zero before it; null for another kind.</summary>
    public int? DayOffset { get; private set; }

    /// <summary>What <see cref="DayOffset" /> counts; null for another kind.</summary>
    public RuleDayUnit? DayUnit { get; private set; }

    /// <summary>The id of the project to add the task to or make one in; null for another kind.</summary>
    public long? ProjectId { get; private set; }

    /// <summary>The subtasks to add, or the one task to make; null for another kind.</summary>
    public RuleNewTasks? NewTasks { get; private set; }

    /// <summary>The Expected deliverables to add; null for another kind.</summary>
    public RuleExpected? Expected { get; private set; }

    /// <summary>What the action does.</summary>
    [NotMapped]
    public RuleEffect Effect
    {
        get => new(Kind, SectionId, Status)
        {
            PersonId = PersonId,
            TeamId = TeamId,
            RoleId = RoleId,
            Comment = Comment,
            People = RulePeople.Of(FollowerIds),
            RolePeople = RulePeople.Of(FollowerRoleIds),
            Roles = Roles,
            FieldId = FieldId,
            Value = new FieldAnswer(FieldText, FieldNumber, OptionId, FieldDate, FieldSeconds) is { IsEmpty: false } value ? value : null,
            TagId = TagId,
            Date = Date,
            CountedFrom = CountedFrom,
            Day = DayOffset is { } offset && DayUnit is { } unit ? new RuleDay(offset, unit) : null,
            ProjectId = ProjectId,
            NewTasks = NewTasks,
            Expected = Expected,
        };
        protected init
        {
            (Kind, SectionId, Status) = (value.Kind, value.SectionId, value.Status);
            (PersonId, TeamId, RoleId, Comment) = (value.PersonId, value.TeamId, value.RoleId, value.Comment);
            (FollowerIds, FollowerRoleIds, Roles) = (value.People?.Ids.ToArray() ?? [], value.RolePeople?.Ids.ToArray() ?? [], value.Roles);
            (FieldId, FieldText, FieldNumber, OptionId) = (value.FieldId, value.Value?.Text, value.Value?.Number, value.Value?.OptionId);
            (FieldDate, FieldSeconds) = (value.Value?.Date, value.Value?.Seconds);
            (TagId, ProjectId, NewTasks, Expected) = (value.TagId, value.ProjectId, value.NewTasks, value.Expected);
            (Date, CountedFrom, DayOffset, DayUnit) = (value.Date, value.CountedFrom, value.Day?.Offset, value.Day?.Unit);
        }
    }
}
