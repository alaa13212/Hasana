using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>What creating a project, portfolio or goal asks about its readers: who may read it and the people it is shared with.</summary>
public abstract class SharedItemFormBase
{
    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; } = ItemVisibility.Public;

    /// <summary>The ids of the people the item is shared with from the start, who become its members.</summary>
    public IReadOnlyList<long> MemberIds { get; set; } = [];
}
