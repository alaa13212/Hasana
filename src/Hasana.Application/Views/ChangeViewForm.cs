namespace Hasana.Application.Views;

/// <summary>What changing a shared view asks: the view and what the page holds now, which replaces what it held.</summary>
public sealed class ChangeViewForm : ViewReference
{
    public SavedViewSettings Settings { get; set; } = new();
}
