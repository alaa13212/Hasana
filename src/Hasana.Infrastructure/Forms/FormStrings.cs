using System.Resources;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Forms;

/// <summary>The words Hasana writes for a Form and its answers, in every listed language.</summary>
internal static class FormStrings
{
    private static readonly ResourceManager STRINGS = new(typeof(FormStrings));

    /// <summary>The words <paramref name="key" /> names, in <paramref name="language" />.</summary>
    public static string Get(string key, Language language) => STRINGS.GetString(key, language.CreateCulture())!;
}
