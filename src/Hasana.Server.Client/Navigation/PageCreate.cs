namespace Hasana.Server.Client.Navigation;

/// <summary>Something the page on the screen creates with a button of its own, which the Create menu offers on a phone.</summary>
/// <param name="ButtonId">The element id of the page's button.</param>
/// <param name="Name">The words on the button.</param>
public sealed record PageCreate(string ButtonId, string Name)
{
    /// <summary>The key of the entry of the Create menu that creates the same on every page; null for none.</summary>
    public string? SameAs { get; init; }
}
