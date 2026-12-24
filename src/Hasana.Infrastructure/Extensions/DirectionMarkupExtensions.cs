using System.Text;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Writes the direction of texts into HTML.</summary>
internal static class DirectionMarkupExtensions
{
    /// <summary>The direction all of <paramref name="texts" /> together have; left to right when they hold no words.</summary>
    public static TextDirection Direction(this IEnumerable<string> texts) => WordTally.Of(string.Join(' ', texts)).Direction ?? TextDirection.Ltr;

    /// <summary>Adds the <c>dir</c> attribute for <paramref name="direction" /> to an open tag; nothing when it is null.</summary>
    public static StringBuilder AppendDirection(this StringBuilder html, TextDirection? direction) =>
        direction is { } known ? html.Append(" dir=").Append(known.ToHtmlDirection()) : html;
}
