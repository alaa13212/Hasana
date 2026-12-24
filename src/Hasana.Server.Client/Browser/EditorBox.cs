namespace Hasana.Server.Client.Browser;

/// <summary>A box of the page that shows at the cursor of a text.</summary>
public sealed record EditorBox
{
    /// <summary>The element id of the box.</summary>
    public required string Id { get; init; }

    /// <summary>The element id of the list whose options the arrow keys move through; null for a box that is no menu.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public string? ListId { get; init; }

    /// <summary>The element id of the option that Enter picks; null for none.</summary>
    public string? OptionId { get; init; }

    /// <summary>Whether options are being looked for, which Enter waits for.</summary>
    public bool IsBusy { get; init; }
}
