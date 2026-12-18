namespace Hasana.Application.Import;

/// <summary>A zip to download: its Content-Disposition header and what writes it into a stream.</summary>
public sealed record RawCrawlZip(string Disposition, Func<Stream, CancellationToken, Task> WriteAsync);
