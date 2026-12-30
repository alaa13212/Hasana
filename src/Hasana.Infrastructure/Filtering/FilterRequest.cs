using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Filtering;

/// <summary>A filter to run: its conditions, what the reader may read, and the project whose page it narrows, null away from one.</summary>
internal readonly record struct FilterRequest(FilterGroup? Filter, ReadScope Scope, long? ProjectId = null)
{
    /// <summary>A second reader, who must be allowed to read whatever a condition looks at too; null for none.</summary>
    public ReadScope? AlsoReadBy { get; init; }

    /// <summary>The organisation's working calendar, when it was read already; null to have it read.</summary>
    public WorkingCalendar? Calendar { get; init; }

    /// <summary>Whether <see cref="Views.IStaleConditions" /> marked the conditions already; false to have those marked that name something gone or that <c>Scope</c> may not read.</summary>
    public bool IsMarked { get; init; }
}
