using Hasana.Domain.Reviews;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>The drawn icon of a deliverable kind's icon.</summary>
public static class DeliverableIconExtensions
{
    /// <summary>The icon that draws <paramref name="icon" />.</summary>
    public static IconName ToIconName(this DeliverableIcon icon) => icon switch
    {
        DeliverableIcon.Link => IconName.Link,
        DeliverableIcon.File => IconName.File,
        DeliverableIcon.Video => IconName.Video,
        DeliverableIcon.Design => IconName.Design,
        DeliverableIcon.Image => IconName.Image,
        DeliverableIcon.Code => IconName.Code,
        DeliverableIcon.PullRequest => IconName.PullRequest,
        _ => throw new ArgumentOutOfRangeException(nameof(icon)),
    };
}
