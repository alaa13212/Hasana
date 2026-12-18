using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict or decision waited for on a task, with the date it is wanted by and when it was asked for.</summary>
internal readonly record struct OwedAnswer(long TaskId, OwedKind Kind, DateOnly DueDate, DateTimeOffset AskedAt);
