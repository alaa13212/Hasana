using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A deliverable a request asks approval for, and the Expected deliverable it is asked as, which then names it; null for none.</summary>
internal sealed record AskedDeliverable(DeliverableForm Form, ExpectedDeliverable? Item = null)
{
    /// <summary>Empty when it is given no name.</summary>
    public string Name => Item is null ? Form.Name.Trim() : Item.GoesBy.Name ?? string.Empty;

    public long? KindId => Item is null ? Form.KindId : Item.KindId;

    public bool IsOptional => Item is null && Form.IsOptional;
}
