using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Visibility;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What making a project template asks: its name, the team that owns it and who may use it.</summary>
public abstract class ProjectTemplatePlaceFormBase
{
    [ValidDisplayName(Refusal.MissingProjectTemplateName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the owning team; null until one is picked.</summary>
    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }

    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; } = ItemVisibility.Public;
}
