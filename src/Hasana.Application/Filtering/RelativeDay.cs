namespace Hasana.Application.Filtering;

/// <summary>A day, period or span of days a date condition names, from today or as written.</summary>
public enum RelativeDay
{
    /// <summary>A date written out.</summary>
    On,

    Today,

    Yesterday,

    Tomorrow,

    /// <summary>A number of days before today.</summary>
    DaysAgo,

    /// <summary>A number of days after today.</summary>
    DaysAhead,

    /// <summary>Today and a number of days after it.</summary>
    NextDays,

    /// <summary>Today and a number of days before it.</summary>
    LastDays,

    ThisWeek,

    LastWeek,

    NextWeek,

    ThisMonth,

    LastMonth,

    NextMonth,

    /// <summary>From one written date to another, either of which may be left open.</summary>
    Between,
}
