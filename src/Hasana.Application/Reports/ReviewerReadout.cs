using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>Whom an ask was made of, with the name of the person or team, whether the person is no Former member and whether the reader may see their figures.</summary>
public readonly record struct ReviewerReadout(Askee Askee, string? Name, bool IsCurrent, bool IsNameable);
