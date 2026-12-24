using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Push;

/// <summary>Whether a person wants the notices of a topic as push messages, once they chose.</summary>
[PrimaryKey(nameof(PersonId), nameof(Topic))]
public sealed class PushChoice
{
    public long PersonId { get; set; }

    public NoticeTopic Topic { get; set; }

    public bool IsOn { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>Whether the notices of <paramref name="topic" /> are sent to a person who chose nothing about them.</summary>
    public static bool IsOnAtFirst(NoticeTopic topic) => topic != NoticeTopic.RestOfActivity;
}
