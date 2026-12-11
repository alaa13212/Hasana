namespace Hasana.Domain.Comments;

/// <summary>What a mention names.</summary>
public enum MentionKind
{
    Person,

    Task,

    Team,

    Project,

    /// <summary>A portfolio; accepted as a target, though no portfolio exists until Phase 2.</summary>
    Portfolio,
}
