namespace Hasana.Server.Client.Navigation;

/// <summary>The names that links gave the pages of the site they lead to.</summary>
public interface IKnownNames
{
    /// <summary>Keeps <paramref name="name" /> as that of the page at <paramref name="address" />, a path with its query.</summary>
    void Note(string address, string name);

    /// <summary>The name of the page at <paramref name="address" />, a path with its query; null while no link named it.</summary>
    string? Find(string address);
}
