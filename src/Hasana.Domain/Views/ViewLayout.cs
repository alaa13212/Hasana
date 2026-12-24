namespace Hasana.Domain.Views;

/// <summary>How a project page opens: its tasks as a list, a board, a Timeline or a Calendar view, or its Overview tab.</summary>
public enum ViewLayout
{
    /// <summary>The List view.</summary>
    List,

    /// <summary>The Board view.</summary>
    Board,

    /// <summary>The Overview tab.</summary>
    Overview,

    /// <summary>The Timeline of a Delivery project.</summary>
    Timeline,

    /// <summary>The Calendar view.</summary>
    Calendar,
}
