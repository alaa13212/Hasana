namespace Hasana.Infrastructure.RichText;

/// <summary>Turns stored rich text into the HTML a page shows.</summary>
internal interface IRichText
{
    /// <summary>The HTML of <paramref name="markdown" />, with every <c>hasana:</c> link showing the current name of its item.</summary>
    Task<string> RenderAsync(string markdown, CancellationToken cancellationToken);
}
