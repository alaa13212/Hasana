using System.Resources;
using Hasana.Application.Forms;
using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Forms;

/// <summary>The words Hasana writes for a Form and its answers, in every listed language.</summary>
internal static class FormStrings
{
    private static readonly ResourceManager STRINGS = new(typeof(FormStrings));

    /// <summary>The words the questions a new Form starts with have, in the language of <paramref name="page" />: what is needed, and when.</summary>
    public static FormStartingWords StartingWords(IPageLanguage page)
    {
        Language language = page.Current ?? Language.WORKSPACE_DEFAULT;
        return new FormStartingWords(Get("WhatDoYouNeed", language), Get("WhenDoYouNeedIt", language));
    }

    /// <summary>The words <paramref name="key" /> names, in <paramref name="language" />.</summary>
    public static string Get(string key, Language language) => STRINGS.GetString(key, language.CreateCulture())!;
}
