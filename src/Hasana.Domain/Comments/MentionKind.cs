namespace Hasana.Domain.Comments;

/// <summary>What a mention names.</summary>
public enum MentionKind
{
    Person,

    Task,

    Team,

    Project,

    /// <summary>A portfolio.</summary>
    Portfolio,
}
