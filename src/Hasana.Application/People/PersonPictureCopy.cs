namespace Hasana.Application.People;

/// <summary>One of the square copies of the Person picture with <paramref name="Id" />.</summary>
public sealed record PersonPictureCopy(long Id, PersonPictureSize Size);
