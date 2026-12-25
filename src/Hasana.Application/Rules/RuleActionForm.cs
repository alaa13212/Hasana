using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>One action of a Rule, as it is chosen.</summary>
public sealed class RuleActionForm : RuleStepFormBase
{
    /// <summary>What the Rule does; null until it is chosen.</summary>
    public RuleActionKind? Kind { get; set; }

    /// <summary>The comment to add, as Markdown.</summary>
    [MaxTextLength(Refusal.RuleCommentTooLong, RuleEffect.MAX_COMMENT_LENGTH * MentionLink.TYPED_LENGTH_FACTOR)]
    public string Comment { get; set; } = string.Empty;

    /// <summary>The ids of the people who are to follow.</summary>
    public List<long> FollowerIds { get; set; } = new();

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; set; }

    /// <summary>Whether nothing is left to choose.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsComplete => ToEffect() is { IsComplete: true };

    /// <summary>What the action does, as chosen; null until its kind is.</summary>
    public RuleEffect? ToEffect() => Kind is not { } kind ? null : new RuleEffect(kind, SectionId, Status)
    {
        PersonId = PersonId,
        TeamId = TeamId,
        Comment = Comment.Length == 0 ? null : Comment,
        People = RulePeople.Of(FollowerIds),
        Roles = Roles,
    };

    /// <summary>Turns the action into one of <paramref name="kind" /> with everything left to choose, unless it is one already.</summary>
    public void Become(RuleActionKind? kind)
    {
        if (kind == Kind)
            return;

        Take(kind is { } chosen ? RuleEffect.Of(chosen) : default);
        Kind = kind;
    }

    /// <summary>The answers of <paramref name="effect" />, to be changed.</summary>
    public static RuleActionForm From(RuleEffect effect)
    {
        RuleActionForm form = new();
        form.Take(effect);
        return form;
    }

    private void Take(RuleEffect effect)
    {
        (Kind, SectionId, Status) = (effect.Kind, effect.SectionId, effect.Status);
        (PersonId, TeamId, Comment) = (effect.PersonId, effect.TeamId, effect.Comment ?? string.Empty);
        (FollowerIds, Roles) = (effect.People?.Ids.ToList() ?? [], effect.Roles);
    }
}
