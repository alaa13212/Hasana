using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Something Asana held that does not arrive as it was, with its name and its day in Asana where it has them.</summary>
internal readonly record struct ReportedLoss(ImportReportKind Kind, string? Subject = null, DateOnly? Date = null);
