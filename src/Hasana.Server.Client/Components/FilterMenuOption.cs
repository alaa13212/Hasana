namespace Hasana.Server.Client.Components;

/// <summary>One line of a list in the filter menu: a field to open or a value to pick.</summary>
/// <param name="Key">What tells the line from the others of its list.</param>
/// <param name="Text">The words the line shows.</param>
public sealed record FilterMenuOption(string Key, string Text)
{
    /// <summary>The box or button before the words.</summary>
    public FilterOptionMark Mark { get; init; }

    /// <summary>Whether the value is picked, or the field is the open one.</summary>
    public bool IsOn { get; init; }

    /// <summary>Whether the line opens a field.</summary>
    public bool IsField { get; init; }

    /// <summary>The icon before the words; null for none.</summary>
    public IconName? Icon { get; init; }

    /// <summary>What is asked of the field, at the end of its line; null for nothing.</summary>
    public string? Asked { get; init; }

    /// <summary>How many the page would show with the value, at the end of its line; null where that is not known.</summary>
    public int? Count { get; init; }

    /// <summary>The words above the lines this one stands with; null for none.</summary>
    public string? Group { get; init; }

    /// <summary>The icon before <see cref="Group" />; null for none.</summary>
    public IconName? GroupIcon { get; init; }

    /// <summary>What a screen reader calls the line; null for <see cref="Text" />.</summary>
    public string? Label { get; init; }
}
