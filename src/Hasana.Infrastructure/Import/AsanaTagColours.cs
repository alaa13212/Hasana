using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Import;

/// <summary>Maps the colours Asana gives a tag to the nearest colours Hasana has.</summary>
internal static class AsanaTagColours
{
    private static readonly (string Hue, TagColour Colour)[] NEAREST =
    [
        ("blue-green", TagColour.Teal),
        ("aqua", TagColour.Cyan),
        ("indigo", TagColour.Purple),
        ("magenta", TagColour.Red),
        ("pink", TagColour.Red),
        ("red", TagColour.Red),
        ("orange", TagColour.Orange),
        ("brown", TagColour.Orange),
        ("yellow", TagColour.Yellow),
        ("green", TagColour.Green),
        ("teal", TagColour.Teal),
        ("blue", TagColour.Blue),
        ("purple", TagColour.Purple),
        ("gray", TagColour.Cyan),
    ];

    /// <summary>The Hasana colour nearest to <paramref name="asanaColour" />, such as <c>dark-red</c>; null when it names none.</summary>
    public static TagColour? Nearest(string? asanaColour) =>
        asanaColour is null ? null : NEAREST.Where(entry => asanaColour.Contains(entry.Hue, StringComparison.OrdinalIgnoreCase)).Select(entry => (TagColour?)entry.Colour).FirstOrDefault();
}
