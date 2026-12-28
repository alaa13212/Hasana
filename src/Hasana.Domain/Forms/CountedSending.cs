using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>One sending of a Form that made a task, by someone signed in or by their agent, kept for a day to limit how often they send it.</summary>
[Index(nameof(FormId), nameof(PersonId), nameof(At))]
[Index(nameof(At))]
public sealed class CountedSending
{
    /// <summary>How many times one person sends the same Form within <see cref="LIMITED_OVER" />.</summary>
    public const int MAX_PER_PERSON = 60;

    /// <summary>The time over which the sendings of one person are counted.</summary>
    public static readonly TimeSpan LIMITED_OVER = TimeSpan.FromHours(1);

    /// <summary>How long a sending is kept.</summary>
    public static readonly TimeSpan KEPT_FOR = TimeSpan.FromDays(1);

    public long Id { get; set; }

    public long FormId { get; set; }

    /// <summary>The id of the sender, or of the person the agent acted for.</summary>
    public long PersonId { get; set; }

    public DateTimeOffset At { get; set; }

    public Form Form { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
