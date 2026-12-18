namespace Hasana.Application.Views;

/// <summary>What saving a page's default asks: the page and what it holds now.</summary>
public sealed class SaveDefaultForm
{
    public SavedViewTarget Target { get; set; } = new();

    public SavedViewSettings Settings { get; set; } = new();
}
