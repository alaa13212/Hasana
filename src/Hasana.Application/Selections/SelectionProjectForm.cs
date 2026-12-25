namespace Hasana.Application.Selections;

/// <summary>What taking a Selection out of a project asks: its tasks and the project.</summary>
public sealed class SelectionProjectForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    public long ProjectId { get; set; }
}
