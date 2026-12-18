namespace Hasana.Infrastructure.Filtering;

/// <summary>The database functions that count on the organisation's working calendar.</summary>
internal static class CalendarFunctions
{
    /// <summary>The name of the function that counts working days.</summary>
    public const string WORKING_DAYS_NAME = "hasana_working_days";

    /// <summary>
    ///     The working days after the date of <paramref name="from" /> up to and including that of <paramref name="to" />, both in the
    ///     organisation's time zone.
    /// </summary>
    public static int WorkingDays(DateTimeOffset from, DateTimeOffset to) => throw new NotSupportedException("Runs in the database.");
}
