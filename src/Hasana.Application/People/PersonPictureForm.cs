using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.People;

/// <summary>A new picture of the person sending it.</summary>
public sealed class PersonPictureForm
{
    /// <summary>The most bytes the file has.</summary>
    public const int SIZE_LIMIT = 15 * 1024 * 1024;

    /// <summary>The picture file, of which the middle square is kept.</summary>
    [MaxCount(Refusal.PersonPictureTooLarge, SIZE_LIMIT)]
    public byte[] Content { get; set; } = [];
}
