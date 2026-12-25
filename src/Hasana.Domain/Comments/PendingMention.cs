using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A Mention someone put into a description, or took out of it, while they are writing it.</summary>
[Index(nameof(ItemKind), nameof(ItemId), nameof(Kind), nameof(TargetId), IsUnique = true)]
public sealed class PendingMention
{
    public long Id { get; set; }

    public DescribedKind ItemKind { get; set; }

    /// <summary>The id of the task, project or goal described.</summary>
    public long ItemId { get; set; }

    public MentionKind Kind { get; set; }

    /// <summary>The id of the person, team or task named.</summary>
    public long TargetId { get; set; }

    /// <summary>The id of who is writing.</summary>
    public long WriterId { get; set; }

    /// <summary>Whether nothing was done about the Mention yet; false for one the description had before the writing began.</summary>
    public bool IsNew { get; set; }

    /// <summary>When the writer last saved the description.</summary>
    public DateTimeOffset WrittenAt { get; set; }

    public Person Writer { get; set; } = null!;

    /// <summary>What the Mention names.</summary>
    public MentionLink Link => new(Kind, TargetId);
}
