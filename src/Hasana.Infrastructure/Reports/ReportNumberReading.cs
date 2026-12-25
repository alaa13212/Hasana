using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>The tasks behind a number of a Report by id, those the caller may not read among them, and how many reviews of people whose figures they may not see are left out.</summary>
internal sealed record ReportNumberReading(IReadOnlyDictionary<long, ReportedTask> Tasks, int OtherReviews);
