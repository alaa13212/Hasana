// ReSharper disable NotAccessedPositionalProperty.Global -- two of these are compared as a whole.
namespace Hasana.Domain.DailyRoutines;

/// <summary>When the Daily routine reminds on one day, in the time zone with the IANA name <paramref name="TimeZone" />.</summary>
public readonly record struct DailyRoutineReminderTime(string TimeZone, DateOnly Day, TimeOnly Time);
