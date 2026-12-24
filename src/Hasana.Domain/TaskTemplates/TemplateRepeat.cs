using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.TaskTemplates;

/// <summary>The pattern of the Repeat a task made from a <see cref="TaskTemplate" /> gets, counted from its Due date.</summary>
[ComplexType]
public sealed class TemplateRepeat
{
    public RepeatKind Kind { get; set; }

    public RepeatUnit Unit { get; set; }

    public int Interval { get; set; } = 1;

    public DayOfWeek[] Weekdays { get; set; } = [];

    [NotMapped]
    public RepeatPattern Pattern => new(Kind, Unit, Interval, Weekdays);

    /// <summary>What is kept of <paramref name="pattern" />; null for none.</summary>
    public static TemplateRepeat? Of(RepeatPattern? pattern) => pattern is { } chosen
        ? new TemplateRepeat { Kind = chosen.Kind, Unit = chosen.Unit, Interval = chosen.Interval, Weekdays = chosen.Weekdays.Distinct().Order().ToArray() }
        : null;
}
