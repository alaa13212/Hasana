using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.People;

/// <summary>A picture of a person, kept in file storage as Hasana's own square copies; another from the same source takes its place.</summary>
[Index(nameof(PersonId), nameof(Source), IsUnique = true)]
[Index(nameof(Key))]
public sealed class PersonPicture
{
    private const int KEY_LENGTH = 32;
    private const int HASH_LENGTH = 64;

    /// <summary>
    ///     Whether a picture is the one Hasana shows of its person: none after a removal, else the one from the source the person picked, else the one from the first source that
    ///     has one.
    /// </summary>
    public static readonly Expression<Func<PersonPicture, bool>> IS_SHOWN = picture =>
        !picture.Person.HasRemovedPicture
        && (picture.Source == picture.Person.PickedPictureSource
            || !picture.Person.Pictures.Any(other => other.Source == picture.Person.PickedPictureSource || other.Source < picture.Source));

    public long Id { get; set; }

    public long PersonId { get; set; }

    public PersonPictureSource Source { get; set; }

    /// <summary>The storage key of the large copy, beside which the small one lies.</summary>
    [StringLength(KEY_LENGTH)] public string Key { get; set; } = string.Empty;

    /// <summary>The SHA-256 of the file the copies were made from, in lower-case hexadecimal.</summary>
    [StringLength(HASH_LENGTH)] public string FileHash { get; set; } = string.Empty;

    public Person Person { get; set; } = null!;
}
