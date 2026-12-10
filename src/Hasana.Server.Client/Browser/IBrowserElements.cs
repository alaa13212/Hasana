
namespace Hasana.Server.Client.Browser;

/// <summary>Focus and selection inside the page.</summary>
public interface IBrowserElements
{
    /// <summary>Moves focus to the text input with <paramref name="elementId" /> and selects all its text.</summary>
    Task SelectTextAsync(string elementId);
}
