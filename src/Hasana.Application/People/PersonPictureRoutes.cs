using Hasana.Domain.Extensions;
using Hasana.RemoteService;

namespace Hasana.Application.People;

/// <summary>The addresses Person pictures are read from, which are not remote service calls.</summary>
public static class PersonPictureRoutes
{
    public const string PREFIX = $"{RemoteRoutes.PREFIX}/people/pictures";

    /// <summary>The path of a copy of the picture with <paramref name="pictureId" />, which always gives the same bytes.</summary>
    public static string PathOf(long pictureId, PersonPictureSize size) => $"/{PREFIX}/{pictureId.ToInvariantString()}/{size}";
}
