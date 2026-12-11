using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What opening a project's List or Board view asks: the project and the completion filter, or null for the project's default.</summary>
public sealed class ProjectQuery
{
    public long ProjectId { get; set; }

    public TaskFilter? Filter { get; set; }

    /// <summary>The days back from now that count as recently completed; null for the Backlog completion window. At least 1.</summary>
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? WindowDays { get; set; }

    /// <summary>The date completed work counts from, which wins over <see cref="WindowDays" />; null for none.</summary>
    public DateOnly? Since { get; set; }
}
