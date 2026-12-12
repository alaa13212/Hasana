using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What creating a project asks: its name, its kind, who may read it, the team that owns it and the people it is shared with.</summary>
public sealed class NewProjectForm
{
    [ValidDisplayName(Refusal.MissingProjectName)]
    public string Name { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownProjectKind)]
    public ProjectKind Kind { get; set; } = ProjectKind.Delivery;

    [DefinedValue(Refusal.UnknownProjectVisibility)]
    public ProjectVisibility Visibility { get; set; } = ProjectVisibility.Public;

    /// <summary>The id of the owning team; null until one is picked.</summary>
    [Chosen(Refusal.UnknownTeam)]
    public long? TeamId { get; set; }

    /// <summary>The ids of the people the project is shared with from the start, who become its members.</summary>
    public IReadOnlyList<long> MemberIds { get; set; } = [];
}
