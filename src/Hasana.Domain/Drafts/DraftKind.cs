namespace Hasana.Domain.Drafts;

/// <summary>What a draft is the unfinished text of.</summary>
public enum DraftKind
{
    /// <summary>The description of a task.</summary>
    Description,

    /// <summary>A comment on a task that is not posted yet.</summary>
    Comment,
}
