using Hasana.Application.Refusals;

namespace Hasana.Application.Forms;

/// <summary>Takes in the files people without an account add to Public forms, over the address of <see cref="PublicFormRoutes" />, and never gives one out.</summary>
public interface IPublicFormFileService
{
    /// <summary>Stores a file for a sending of the Form, kept for a day unless it is sent; the seal that names it in <see cref="AnswerFile.Seal" />.</summary>
    /// <exception cref="RefusedException">
    ///     The Form takes no answers from outside now or asks for no files, the install has no malware scanner, the file is too large, or the connection adds too many.
    /// </exception>
    Task<string> AddAsync(NewPublicFormFile file, CancellationToken cancellationToken);
}
