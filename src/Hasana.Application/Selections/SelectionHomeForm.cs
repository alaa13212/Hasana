using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Selections;

/// <summary>What adding a Selection to a project asks: its tasks, the project and the section if any.</summary>
public sealed class SelectionHomeForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject, Refusal.UnknownProject)]
    public long? ProjectId { get; set; }

    /// <summary>The id of the section of the project the tasks go in; null for no section.</summary>
    public long? SectionId { get; set; }
}
