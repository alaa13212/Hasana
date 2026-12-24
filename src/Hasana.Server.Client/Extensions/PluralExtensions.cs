using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words that change with a count.</summary>
public static class PluralExtensions
{
    /// <summary>The key of the words for <paramref name="count" /> things: <paramref name="key" /> then the count's <see cref="PluralForms.PluralForm" />.</summary>
    public static string PluralKey(this string key, int count) => key + count.PluralForm();
}
