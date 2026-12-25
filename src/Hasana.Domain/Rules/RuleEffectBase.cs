using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Rules;

/// <summary>What an action does, at its place in a Rule.</summary>
public abstract class RuleEffectBase
{
    /// <summary>Where the action stands in its Rule, counting from 1.</summary>
    public int Position { get; set; }

    public RuleActionKind Kind { get; private set; }

    /// <summary>The id of the section to move to, or to put the task in that is added or made; null for none, for another kind, and once that section was removed.</summary>
    public long? SectionId { get; private set; }

    /// <summary>Whether the action names a section, there still or removed since.</summary>
    public bool HasSection { get; private set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; private set; }

    /// <summary>The id of the person to assign to; null for another kind, for a team, and once that person was removed.</summary>
    public long? PersonId { get; private set; }

    /// <summary>The id of the team whose Intake to send to; null for another kind, for a person, and once that team was removed.</summary>
    public long? TeamId { get; private set; }

    /// <summary>The comment to add, as Markdown; null for another kind.</summary>
    [StringLength(RuleEffect.MAX_COMMENT_LENGTH)]
    public string? Comment { get; private set; }

    /// <summary>The ids of the people who are to follow; empty for another kind.</summary>
    public long[] FollowerIds { get; private set; } = [];

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; private set; }

    /// <summary>The id of the Custom field to set or clear; null for another kind, and once that field was removed.</summary>
    public long? FieldId { get; private set; }

    /// <summary>The text a Text field is set to; null for another.</summary>
    [StringLength(CustomField.MAX_TEXT_LENGTH)]
    public string? FieldText { get; private set; }

    /// <summary>The number a Number field is set to; null for another.</summary>
    public decimal? FieldNumber { get; private set; }

    /// <summary>The id of the option a Dropdown field is set to; null for another, and once that option was removed.</summary>
    public long? OptionId { get; private set; }

    /// <summary>The id of the Tag to add or remove; null for another kind, and once that Tag was removed.</summary>
    public long? TagId { get; private set; }

    /// <summary>The date to set, move or clear; null for another kind.</summary>
    public RuleDate? Date { get; private set; }

    /// <summary>The date of the task that <see cref="DayOffset" /> is counted from; null for the day the Rule runs.</summary>
    public RuleDate? CountedFrom { get; private set; }

    /// <summary>How many days after what it is counted from the date is set to, below zero before it; null for another kind.</summary>
    public int? DayOffset { get; private set; }

    /// <summary>What <see cref="DayOffset" /> counts; null for another kind.</summary>
    public RuleDayUnit? DayUnit { get; private set; }

    /// <summary>The id of the project to add the task to or make one in; null for another kind, and once that project was removed.</summary>
    public long? ProjectId { get; private set; }

    /// <summary>The subtasks to add, or the one task to make; null for another kind.</summary>
    public RuleNewTasks? NewTasks { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Section? Section { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Person? Person { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Team? Team { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public CustomField? Field { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public CustomFieldOption? Option { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Tag? Tag { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Project? Project { get; set; }

    /// <summary>What the action does.</summary>
    [NotMapped]
    public RuleEffect Effect
    {
        get => new(Kind, SectionId, Status)
        {
            IsSectionGone = HasSection && SectionId is null,
            PersonId = PersonId,
            TeamId = TeamId,
            Comment = Comment,
            People = RulePeople.Of(FollowerIds),
            Roles = Roles,
            FieldId = FieldId,
            Value = new FieldAnswer(FieldText, FieldNumber, OptionId) is { IsEmpty: false } value ? value : null,
            TagId = TagId,
            Date = Date,
            CountedFrom = CountedFrom,
            Day = DayOffset is { } offset && DayUnit is { } unit ? new RuleDay(offset, unit) : null,
            ProjectId = ProjectId,
            NewTasks = NewTasks,
        };
        protected init
        {
            (Kind, SectionId, Status) = (value.Kind, value.SectionId, value.Status);
            HasSection = value.SectionId is not null || value.IsSectionGone;
            (PersonId, TeamId, Comment) = (value.PersonId, value.TeamId, value.Comment);
            (FollowerIds, Roles) = (value.People?.Ids.ToArray() ?? [], value.Roles);
            (FieldId, FieldText, FieldNumber, OptionId) = (value.FieldId, value.Value?.Text, value.Value?.Number, value.Value?.OptionId);
            (TagId, ProjectId, NewTasks) = (value.TagId, value.ProjectId, value.NewTasks);
            (Date, CountedFrom, DayOffset, DayUnit) = (value.Date, value.CountedFrom, value.Day?.Offset, value.Day?.Unit);
        }
    }
}
