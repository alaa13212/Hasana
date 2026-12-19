using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>How a task repeats and the date its pattern last gave.</summary>
public sealed record RepeatView(RepeatPattern Pattern, DateOnly ScheduledDate)
{
    /// <summary>The view of <paramref name="repeat" />.</summary>
    public static RepeatView From(Repeat repeat) => new(repeat.Pattern, repeat.ScheduledDate);
}
