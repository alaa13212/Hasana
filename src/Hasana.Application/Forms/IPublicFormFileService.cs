using Hasana.Application.Attachments;
using Hasana.Application.Refusals;

namespace Hasana.Application.Forms;

/// <summary>Takes in the files people without an account add to Public forms, and gives out the pictures of introductions, over the addresses of <see cref="PublicFormRoutes" />; it never gives out a file that was added.</summary>
public interface IPublicFormFileService
{
    /// <summary>Stores a file for a sending of the Form, kept for a day unless it is sent; the seal that names it in <see cref="AnswerFile.Seal" />.</summary>
    /// <exception cref="RefusedException">
    ///     The Form takes no answers from outside now or asks for no files, the install has no malware scanner, the file is too large, or the connection adds too many.
    /// </exception>
    Task<string> AddAsync(NewPublicFormFile file, CancellationToken cancellationToken);

    /// <summary>The content of <paramref name="picture" />; null when the introduction shows none by its id that is ready, or the Form takes no answers from outside now.</summary>
    Task<AttachmentContent?> FindPictureAsync(PublicFormPicture picture, CancellationToken cancellationToken);
}
