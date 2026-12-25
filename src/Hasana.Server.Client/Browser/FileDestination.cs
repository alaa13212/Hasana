using Hasana.Application.Attachments;
using Hasana.Application.Forms;

namespace Hasana.Server.Client.Browser;

/// <summary>The address files are sent to, their names still to be added, and the most bytes each may be.</summary>
public sealed record FileDestination(string Address, long SizeLimit)
{
    /// <summary>Where someone signed in sends files for <paramref name="place" />.</summary>
    public static FileDestination For(AttachmentPlace place, long sizeLimit) => new(AttachmentRoutes.UploadPathOf(place), sizeLimit);

    /// <summary>Where someone without an account sends files for <paramref name="form" />; null when it takes none.</summary>
    public static FileDestination? For(PublicFormView form) => form.FileSizeLimit is { } limit ? new FileDestination(PublicFormRoutes.UploadPathOf(form.Form.Key), limit) : null;
}
