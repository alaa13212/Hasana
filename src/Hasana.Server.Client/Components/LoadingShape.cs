namespace Hasana.Server.Client.Components;

/// <summary>What the placeholders of <see cref="Loading" /> are shaped like.</summary>
public enum LoadingShape
{
    /// <summary>Lines of text.</summary>
    Lines,

    /// <summary>The rows of a list.</summary>
    Rows,

    /// <summary>The task table: its headings, a section's name and the rows of its tasks.</summary>
    Table,

    /// <summary>The cards of a board, in columns.</summary>
    Cards,

    /// <summary>The strip of facts of a project's Overview, over lines of text.</summary>
    Overview,

    /// <summary>The bars of a Timeline under its days.</summary>
    Timeline,

    /// <summary>The weeks of a Calendar view under the names of their days.</summary>
    Calendar,
}
