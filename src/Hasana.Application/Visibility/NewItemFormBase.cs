using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>What creating a project or portfolio asks: its name, the team that owns it, who may read it and the people it is shared with.</summary>
public abstract class NewItemFormBase
{
    /// <summary>The item's name, checked under its own kind's refusal.</summary>
    public abstract string Name { get; set; }

    /// <summary>The id of the owning team; null until one is picked.</summary>
    [Chosen(Refusal.UnknownTeam)]
    public long? TeamId { get; set; }

    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; } = ItemVisibility.Public;

    /// <summary>The ids of the people the item is shared with from the start, who become its members.</summary>
    public IReadOnlyList<long> MemberIds { get; set; } = [];
}
