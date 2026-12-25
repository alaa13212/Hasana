using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Forms;

/// <summary>How many Outside requests came through one Form on the last day any came.</summary>
public sealed class OutsideDay
{
    /// <summary>How many Outside requests one Form takes in a day.</summary>
    public const int MAX_REQUESTS = 200;

    [Key] public long FormId { get; set; }

    /// <summary>The day counted, in the organisation's calendar.</summary>
    public DateOnly Day { get; set; }

    public int Requests { get; set; }

    [ForeignKey(nameof(FormId))] public Form Form { get; set; } = null!;

    /// <summary>Whether the Form takes no more Outside requests on <paramref name="today" />.</summary>
    public bool IsFullOn(DateOnly today) => Day == today && Requests >= MAX_REQUESTS;

    /// <summary>Counts one more request on <paramref name="today" />.</summary>
    public void Count(DateOnly today)
    {
        Requests = Day == today ? Requests + 1 : 1;
        Day = today;
    }
}
