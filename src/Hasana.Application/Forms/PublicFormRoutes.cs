using Hasana.Application.Attachments;
using Hasana.Domain.Extensions;
using Hasana.RemoteService;

namespace Hasana.Application.Forms;

/// <summary>The addresses that take in the files of people without an account and give them the pictures of a Public form, which are no remote service calls.</summary>
public static class PublicFormRoutes
{
    /// <summary>Where a file for a Public form is sent, as the body of a POST of <see cref="AttachmentRoutes.UPLOAD_CONTENT_TYPE" />.</summary>
    public const string UPLOAD = $"{RemoteRoutes.PREFIX}/public-forms/files";

    /// <summary>The route of the Text pictures of a Public form, with the key of the Form's link and the picture's id still to fill in.</summary>
    public const string PICTURE = $"{RemoteRoutes.PREFIX}/public-forms/{{key:guid}}/pictures/{{id:long}}";

    /// <summary>The query name of the key of the Form's link.</summary>
    public const string KEY_PARAMETER = "key";

    /// <summary>The address a file for the Public form whose link has <paramref name="key" /> is sent to, its name still to be added as <see cref="AttachmentRoutes.NAME_PARAMETER" />.</summary>
    public static string UploadPathOf(Guid key) => $"{UPLOAD}?{KEY_PARAMETER}={key}";

    /// <summary>The address <paramref name="picture" /> is read from.</summary>
    public static string PicturePathOf(PublicFormPicture picture) => $"/{RemoteRoutes.PREFIX}/public-forms/{picture.Key}/pictures/{picture.Id.ToInvariantString()}";
}
