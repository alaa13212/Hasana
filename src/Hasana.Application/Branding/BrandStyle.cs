using Hasana.Domain.Organisations;

namespace Hasana.Application.Branding;

/// <summary>The style sheet that gives the interface an organisation's brand colours in both modes.</summary>
public static class BrandStyle
{
    private const string LIGHT_PAGE = ":root";
    private const string DARK_PAGE = ":root[data-theme=hasana-dark]";
    private const string LINKS = "a.link:not(.list-row *,.task-table *,.board-card *,.alert *){color:var(--color-primary)}";

    /// <summary>The rules for the colours given as <c>#rrggbb</c>; empty, which leaves Hasana's own colour, unless both are.</summary>
    public static string Css(string? light, string? dark)
    {
        if (BrandColour.Parse(light) is not { } lightColour || BrandColour.Parse(dark) is not { } darkColour)
            return string.Empty;

        return $"{Rules(LIGHT_PAGE, lightColour)}{Rules(DARK_PAGE, darkColour)}{LINKS}";
    }

    private static string Rules(string page, BrandColour colour) => $"{page}{{--color-primary:{colour.Hex};--color-primary-content:{colour.TextColour().Hex}}}";
}
