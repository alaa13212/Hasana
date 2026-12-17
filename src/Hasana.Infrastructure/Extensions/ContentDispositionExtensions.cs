using Hasana.Domain.Attachments;
using Microsoft.Net.Http.Headers;

namespace Hasana.Infrastructure.Extensions;

internal static class ContentDispositionExtensions
{
    private const string INLINE = "inline";
    private const string AS_DOWNLOAD = "attachment";

    /// <summary>The Content-Disposition header of a file called <paramref name="name" />: a download, or shown in the browser.</summary>
    public static string ToContentDisposition(this string name, AttachmentDisplay display)
    {
        ContentDispositionHeaderValue disposition = new(display == AttachmentDisplay.Download ? AS_DOWNLOAD : INLINE);
        disposition.SetHttpFileName(name);
        return disposition.ToString();
    }
}
