namespace Hasana.Application.Filtering;

/// <summary>How many tasks a project's page would show with a day, period or span of days alone in a field.</summary>
public sealed record FilterDateCount(FilterDate Date, int Count);
