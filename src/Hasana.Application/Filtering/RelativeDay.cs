namespace Hasana.Application.Filtering;

/// <summary>A day or period a date condition names, from today or as written.</summary>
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

    ThisWeek,

    LastWeek,

    NextWeek,

    ThisMonth,

    LastMonth,

    NextMonth,
}
