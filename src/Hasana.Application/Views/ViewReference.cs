namespace Hasana.Application.Views;

/// <summary>One view of a page.</summary>
public class ViewReference
{
    public SavedViewTarget Target { get; set; } = new();

    public long ViewId { get; set; }
}
