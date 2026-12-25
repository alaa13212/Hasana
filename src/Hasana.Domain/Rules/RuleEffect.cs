using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What one action of a <see cref="Rule" /> does to the task that started it.</summary>
/// <param name="SectionId">The section to move to; null for another kind, and once that section was removed.</param>
/// <param name="Status">The status to set; null for another kind.</param>
public readonly record struct RuleEffect(RuleActionKind Kind, long? SectionId, WorkStatus? Status)
{
    /// <summary>The longest comment as it is stored.</summary>
    public const int MAX_COMMENT_LENGTH = 2_000;

    /// <summary>The people a comment may mention by what they are to the task.</summary>
    public const RuleRoles MENTIONED_ROLES = RuleRoles.Assignee | RuleRoles.Requester | RuleRoles.SetOffBy;

    /// <summary>The people who may be made to follow by what they are to the task.</summary>
    public const RuleRoles FOLLOWING_ROLES = RuleRoles.Assignee | RuleRoles.Requester;

    /// <summary>The id of the person to assign to; null for another kind, for a team, and once that person was removed.</summary>
    public long? PersonId { get; init; }

    /// <summary>The id of the team whose Intake to send to; null for another kind, for a person, and once that team was removed.</summary>
    public long? TeamId { get; init; }

    /// <summary>The comment to add, as Markdown; null for another kind.</summary>
    public string? Comment { get; init; }

    /// <summary>The people who are to follow; null for another kind and when only <see cref="Roles" /> are.</summary>
    public RulePeople? People { get; init; }

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; init; }

    /// <summary>Whether the effect names what its kind needs and nothing else.</summary>
    public bool IsComplete => Kind switch
    {
        RuleActionKind.MoveToSection => SectionId is not null && this == Of(Kind) with { SectionId = SectionId },
        RuleActionKind.SetStatus => Status is { } status && RuleStatuses.Settable.Contains(status) && this == Of(Kind) with { Status = status },
        RuleActionKind.Assign => PersonId is null != TeamId is null && this == Of(Kind) with { PersonId = PersonId, TeamId = TeamId },
        RuleActionKind.AddComment => !string.IsNullOrWhiteSpace(Comment) && HasOnly(MENTIONED_ROLES) && this == Of(Kind) with { Comment = Comment, Roles = Roles },
        RuleActionKind.AddFollowers => (People is not null || Roles != RuleRoles.None) && HasOnly(FOLLOWING_ROLES) && this == Of(Kind) with { People = People, Roles = Roles },
        _ => false,
    };

    /// <summary>An effect of <paramref name="kind" /> that names nothing yet.</summary>
    public static RuleEffect Of(RuleActionKind kind) => new(kind, null, null);

    private bool HasOnly(RuleRoles allowed) => (Roles & ~allowed) == RuleRoles.None;
}
