using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Components;

/// <summary>
///     What every group and condition of the filter builder offers: the values to pick from, the calendar dates are picked on, whether the page shows one project, and what the
///     filter narrows.
/// </summary>
public sealed record FilterEditorSetup(FilterChoices Choices, WorkingCalendar Calendar, bool IsInProject, FilterOf Of = FilterOf.Tasks);
