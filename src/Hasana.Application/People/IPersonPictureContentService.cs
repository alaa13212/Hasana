namespace Hasana.Application.People;

/// <summary>The bytes of Person pictures.</summary>
public interface IPersonPictureContentService
{
    /// <summary>The content type of every copy.</summary>
    const string CONTENT_TYPE = "image/webp";

    /// <summary>The file of <paramref name="copy" />, which the receiver disposes; null unless its picture is the one shown of its person, or of the reader themselves.</summary>
    Task<Stream?> OpenAsync(PersonPictureCopy copy, CancellationToken cancellationToken);
}
