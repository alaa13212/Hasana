using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

public static class AttachmentIconExtensions
{
    /// <summary>The icon of the kind of <paramref name="attachment" />.</summary>
    public static IconName ToIconName(this AttachmentView attachment)
    {
        if (attachment.Url is not null)
            return IconName.Link;

        AttachmentMedia media = AttachmentMedia.Of(attachment.Name);
        return media.IsPicture ? IconName.Image : media.IsVideo ? IconName.Video : IconName.File;
    }
}
