using System.Linq.Expressions;
using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>Which picture Hasana shows of a person.</summary>
public sealed record ShownPersonPicture(long PersonId, long PictureId)
{
    /// <summary>What names a picture, as the database reads it.</summary>
    public static readonly Expression<Func<PersonPicture, ShownPersonPicture>> FROM_PICTURE = picture => new ShownPersonPicture(picture.PersonId, picture.Id);
}
