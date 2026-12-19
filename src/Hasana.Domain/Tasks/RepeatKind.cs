namespace Hasana.Domain.Tasks;

/// <summary>How a <see cref="Repeat" /> dates the next copy of a task.</summary>
public enum RepeatKind
{
    /// <summary>On the next Working day after the scheduled date.</summary>
    WorkingDays,

    /// <summary>Every week on the chosen weekdays.</summary>
    Weekly,

    /// <summary>Every N months on the day of the month the Repeat started on.</summary>
    Monthly,

    /// <summary>Every N months on the same weekday of the month, such as the second Tuesday.</summary>
    MonthlyWeekday,

    /// <summary>Every year on the date the Repeat started on.</summary>
    Yearly,

    /// <summary>N days after the day the task was completed.</summary>
    AfterCompletion,

    /// <summary>Every N days, weeks on chosen weekdays, months or years.</summary>
    Custom,
}
