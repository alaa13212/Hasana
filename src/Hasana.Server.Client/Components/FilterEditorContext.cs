using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Components;

/// <summary>What every group and condition of the filter builder offers: the values to pick from, the calendar dates are picked on, and whether the page shows one project.</summary>
public sealed record FilterEditorContext(FilterChoices Choices, WorkingCalendar Calendar, bool IsInProject);
