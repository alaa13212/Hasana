using System.Security.Cryptography;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The file <paramref name="Content" />, unchecked, to make a picture of the person with <paramref name="PersonId" /> from.</summary>
internal sealed record NewPersonPicture(long PersonId, PersonPictureSource Source, byte[] Content)
{
    /// <summary>The <see cref="PersonPicture.FileHash" /> of the picture.</summary>
    public string FileHash { get; } = Convert.ToHexStringLower(SHA256.HashData(Content));
}
