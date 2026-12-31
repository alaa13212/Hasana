using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>One action of a Rule, as it is chosen.</summary>
public sealed class RuleActionForm : RuleStepFormBase
{
    /// <summary>What the Rule does; null until it is chosen.</summary>
    public RuleActionKind? Kind { get; set; }

    /// <summary>Whether the person was chosen since the Rule was read, the same one again too: they are then assigned in the team they are in now.</summary>
    public bool IsPersonChosen { get; set; }

    /// <summary>The comment to add or the question to ask, as Markdown.</summary>
    [MaxTextLength(Refusal.RuleCommentTooLong, RuleEffect.MAX_COMMENT_LENGTH * MentionLink.TYPED_LENGTH_FACTOR)]
    public string Comment { get; set; } = string.Empty;

    /// <summary>The ids of the people who are to follow.</summary>
    public List<long> FollowerIds { get; set; } = new();

    /// <summary>The ids of the Template roles whose fillers are to follow.</summary>
    public List<long> FollowerRoleIds { get; set; } = new();

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; set; }

    /// <summary>The text a Text field is set to.</summary>
    [MaxTextLength(Refusal.InvalidFieldValue, CustomField.MAX_TEXT_LENGTH)]
    public string FieldText { get; set; } = string.Empty;

    /// <summary>The number a Number field is set to.</summary>
    public decimal? FieldNumber { get; set; }

    /// <summary>The day a Date field is set to.</summary>
    public DateOnly? FieldDate { get; set; }

    /// <summary>The length a Duration field is set to, in seconds.</summary>
    public int? FieldSeconds { get; set; }

    /// <summary>The date of the task that <see cref="RuleStepFormBase.Day" /> is counted from; null for the day the Rule runs.</summary>
    public RuleDate? CountedFrom { get; set; }

    /// <summary>The project to add the task to or make one in.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The subtasks to add, or the one task to make.</summary>
    public List<RuleNewTaskForm> NewTasks { get; set; } = new();

    /// <summary>The Expected deliverables to add.</summary>
    public List<RuleExpectedForm> Expected { get; set; } = new();

    /// <summary>Whether nothing is left to choose.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsComplete => ToEffect() is { IsComplete: true };

    /// <summary>What the action does, as chosen; null until its kind is.</summary>
    public RuleEffect? ToEffect() => Kind is not { } kind ? null : new RuleEffect(kind, SectionId, Status)
    {
        PersonId = PersonId,
        TeamId = TeamId,
        RoleId = RoleId,
        Comment = Comment.Length == 0 ? null : Comment,
        People = RulePeople.Of(FollowerIds),
        RolePeople = RulePeople.Of(FollowerRoleIds),
        Roles = Roles,
        FieldId = FieldId,
        Value = new FieldAnswer(FieldText.Trim() is { Length: > 0 } text ? text : null, FieldNumber, OptionId, FieldDate, FieldSeconds) is { IsEmpty: false } value ? value : null,
        TagId = TagId,
        Date = Date,
        CountedFrom = CountedFrom,
        Day = Day,
        ProjectId = ProjectId,
        NewTasks = RuleNewTasks.Of(NewTasks.Select(task => task.ToTask())),
        Expected = RuleExpected.Of(Expected.Select(item => item.ToValues())),
    };

    /// <summary>
    ///     Turns the action into one of <paramref name="kind" /> with everything left to choose but the Due date and one unnamed task for a kind about dates or new tasks, unless
    ///     it is one already.
    /// </summary>
    public void Become(RuleActionKind? kind)
    {
        if (kind == Kind)
            return;

        Take(kind is { } chosen ? RuleEffect.Of(chosen) : default);
        Kind = kind;
        Date = kind is RuleActionKind.SetDate or RuleActionKind.ClearDate ? RuleDate.Due : null;
        Day = kind == RuleActionKind.SetDate ? RuleDay.ON_THE_DATE : null;
        NewTasks = kind is RuleActionKind.AddSubtasks or RuleActionKind.CreateTask ? [new RuleNewTaskForm()] : [];
    }

    /// <summary>The answers of <paramref name="effect" />, to be changed.</summary>
    public static RuleActionForm From(RuleEffect effect)
    {
        RuleActionForm form = new();
        form.Take(effect);
        return form;
    }

    /// <summary>An action with the same answers, those still to finish included, that can be changed on its own.</summary>
    public RuleActionForm Copy()
    {
        RuleActionForm copy = (RuleActionForm)MemberwiseClone();
        (copy.FollowerIds, copy.FollowerRoleIds) = ([.. FollowerIds], [.. FollowerRoleIds]);
        copy.NewTasks = NewTasks.Select(task => task.Copy()).ToList();
        copy.Expected = Expected.Select(item => item.Copy()).ToList();
        return copy;
    }

    private void Take(RuleEffect effect)
    {
        (Kind, SectionId, Status) = (effect.Kind, effect.SectionId, effect.Status);
        (PersonId, TeamId, RoleId, Comment) = (effect.PersonId, effect.TeamId, effect.RoleId, effect.Comment ?? string.Empty);
        (FollowerIds, FollowerRoleIds, Roles) = (effect.People?.Ids.ToList() ?? [], effect.RolePeople?.Ids.ToList() ?? [], effect.Roles);
        (FieldId, FieldText, FieldNumber, OptionId) = (effect.FieldId, effect.Value?.Text ?? string.Empty, effect.Value?.Number, effect.Value?.OptionId);
        (FieldDate, FieldSeconds) = (effect.Value?.Date, effect.Value?.Seconds);
        (TagId, ProjectId) = (effect.TagId, effect.ProjectId);
        (Date, CountedFrom, Day) = (effect.Date, effect.CountedFrom, effect.Day);
        NewTasks = effect.NewTasks?.Tasks.Select(RuleNewTaskForm.From).ToList() ?? [];
        Expected = effect.Expected?.Items.Select(RuleExpectedForm.From).ToList() ?? [];
    }
}
