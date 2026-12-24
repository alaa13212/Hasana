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

    /// <summary>An attachment, shown in place when it is a picture or audio written as an image.</summary>
    Attachment,
}
