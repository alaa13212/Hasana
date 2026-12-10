using Ganss.Xss;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Rich text as the editor writes it: HTML that keeps only the formatting the editor offers.</summary>
internal static class RichText
{
    private static readonly string[] ALLOWED_TAGS = ["p", "div", "br", "strong", "b", "em", "i", "u", "s", "a", "ul", "ol", "li", "h2", "h3", "blockquote", "code", "pre"];
    private static readonly string[] ALLOWED_SCHEMES = ["http", "https", "mailto"];

    /// <summary><paramref name="html" /> without any tag, attribute or link address the editor does not offer, such as scripts and event handlers.</summary>
    public static string Sanitise(this string html)
    {
        HtmlSanitizer sanitizer = new();
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedTags.UnionWith(ALLOWED_TAGS);
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.Add("href");
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.UnionWith(ALLOWED_SCHEMES);
        sanitizer.AllowDataAttributes = false;
        return sanitizer.Sanitize(html);
    }
}
