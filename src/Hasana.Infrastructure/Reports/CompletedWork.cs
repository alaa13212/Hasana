namespace Hasana.Infrastructure.Reports;

/// <summary>The tasks a project lists that were last completed from <paramref name="From" /> until just before <paramref name="Until" />.</summary>
internal readonly record struct CompletedWork(long ProjectId, DateTimeOffset From, DateTimeOffset Until);
