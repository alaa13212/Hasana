namespace Hasana.Application.Selections;

/// <summary>What setting or clearing the Requested date of a Selection asks.</summary>
public sealed class SelectionRequestedDateForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>The date every task gets, or null to clear it.</summary>
    public DateOnly? Date { get; set; }
}
