using System.Linq.Expressions;
using Hasana.Domain.People;

namespace Hasana.Application.People;

/// <summary>A picture kept of the reader that is not shown of them, which they may pick to show.</summary>
public sealed record PickablePersonPicture(PersonPictureSource Source, long PictureId)
{
    /// <summary>What a picture offers its person, as the database reads it.</summary>
    public static readonly Expression<Func<PersonPicture, PickablePersonPicture>> FROM_PICTURE = picture => new PickablePersonPicture(picture.Source, picture.Id);
}
