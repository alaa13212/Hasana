using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Filtering;

/// <summary>A filter to run: its conditions, what the reader may read, and the project whose page it narrows, null away from one.</summary>
internal readonly record struct FilterRequest(FilterGroup? Filter, ReadScope Scope, long? ProjectId = null)
{
    /// <summary>The organisation's working calendar, when it was read already; null to have it read.</summary>
    public WorkingCalendar? Calendar { get; init; }
}
