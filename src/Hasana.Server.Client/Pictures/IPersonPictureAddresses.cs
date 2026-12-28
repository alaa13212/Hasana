using Hasana.Application.People;

namespace Hasana.Server.Client.Pictures;

/// <summary>Where the pictures of the workspace's people are read from, as this browser last heard.</summary>
public interface IPersonPictureAddresses
{
    /// <summary>Runs when somebody's picture may have changed.</summary>
    event EventHandler? Changed;

    /// <summary>The address of a copy of the picture of the person with <paramref name="personId" />; null while none is known.</summary>
    string? Find(long personId, PersonPictureSize size);

    /// <summary>Reads who has which picture; one that fails leaves what was known.</summary>
    Task ReloadAsync();
}
