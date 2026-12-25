using Hasana.Application.Attachments;
using Hasana.RemoteService;

namespace Hasana.Application.Forms;

/// <summary>The address that takes in the files of people without an account, which is no remote service call.</summary>
public static class PublicFormRoutes
{
    /// <summary>Where a file for a Public form is sent, as the body of a POST of <see cref="AttachmentRoutes.UPLOAD_CONTENT_TYPE" />.</summary>
    public const string UPLOAD = $"{RemoteRoutes.PREFIX}/public-forms/files";

    /// <summary>The query name of the key of the Form's link.</summary>
    public const string KEY_PARAMETER = "key";

    /// <summary>The address a file for the Public form whose link has <paramref name="key" /> is sent to, its name still to be added as <see cref="AttachmentRoutes.NAME_PARAMETER" />.</summary>
    public static string UploadPathOf(Guid key) => $"{UPLOAD}?{KEY_PARAMETER}={key}";
}
