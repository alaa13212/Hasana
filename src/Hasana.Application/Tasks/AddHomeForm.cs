using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What adding a task to a project asks: the task, the project and the section if any.</summary>
public sealed class AddHomeForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject, Refusal.UnknownProject)]
    public long? ProjectId { get; set; }

    /// <summary>The id of the section of the project the task goes in; null for no section.</summary>
    public long? SectionId { get; set; }
}
