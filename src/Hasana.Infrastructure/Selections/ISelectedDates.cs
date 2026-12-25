using Hasana.Application.Selections;

namespace Hasana.Infrastructure.Selections;

/// <summary>Moves the dates of the tasks of a Selection as one Date change.</summary>
internal interface ISelectedDates
{
    /// <summary>As <see cref="ISelectionService.ChangeDatesAsync" /> says.</summary>
    Task<SelectionDatesResult> ChangeAsync(SelectionDatesForm form, CancellationToken cancellationToken);
}
