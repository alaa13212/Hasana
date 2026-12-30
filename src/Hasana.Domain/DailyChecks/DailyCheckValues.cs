using Hasana.Domain.Localisation;

namespace Hasana.Domain.DailyChecks;

/// <summary>What a workspace admin sets of a Daily check: the time of day its report goes out, in the organisation's time zone, and the language of the report.</summary>
public sealed record DailyCheckValues(TimeOnly Time, Language Language);
