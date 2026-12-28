namespace Hasana.Cli.Extensions;

internal static class TextExtensions
{
    /// <summary>The text without the control characters a terminal acts on, but with its lines and tabs.</summary>
    public static string Printable(this string text) => string.Concat(text.Where(character => character is '\n' or '\t' || !char.IsControl(character)));
}
