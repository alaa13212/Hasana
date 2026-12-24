using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.AccessRequests;

namespace Hasana.Application.AccessRequests;

/// <summary>What asking for access asks: the kind and id of the project, portfolio or goal.</summary>
public sealed class AccessRequestForm
{
    [DefinedValue(Refusal.UnknownAccessItemKind)]
    public AccessItemKind Kind { get; set; }

    public long ItemId { get; set; }

    /// <summary>The item asked for.</summary>
    public AccessItem Item => new(Kind, ItemId);
}
