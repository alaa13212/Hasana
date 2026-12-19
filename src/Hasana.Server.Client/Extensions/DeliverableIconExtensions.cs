using Hasana.Domain.Reviews;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>The drawn icon of a deliverable kind's icon.</summary>
public static class DeliverableIconExtensions
{
    /// <summary>The icon of the same name that draws <paramref name="icon" />.</summary>
    public static IconName ToIconName(this DeliverableIcon icon) => Enum.Parse<IconName>(icon.ToString());
}
