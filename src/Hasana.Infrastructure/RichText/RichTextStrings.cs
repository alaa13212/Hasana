using System.Resources;
using Hasana.Domain.Comments;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.RichText;

/// <summary>The words rich text shows in place of an item the reader may not read, in every listed language.</summary>
internal static class RichTextStrings
{
    private static readonly ResourceManager STRINGS = new(typeof(RichTextStrings));

    /// <summary>"Private person", "Private task" and so on: what a mention of <paramref name="kind" /> shows in <paramref name="language" /> when the reader may not read its target, or it does not exist.</summary>
    public static string PrivateItem(MentionKind kind, Language language) =>
        STRINGS.GetString($"Private{kind}", language.CreateCulture()) ?? throw new InvalidOperationException($"RichTextStrings has no Private{kind}.");
}
