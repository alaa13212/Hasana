using System.Globalization;
using System.Resources;
using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>The words for a project within the name of a Rule, in every listed language.</summary>
internal static class TemplateRuleStrings
{
    private static readonly ResourceManager STRINGS = new(typeof(TemplateRuleStrings));

    /// <summary>The words for a project whose name is left out, in the language of <paramref name="page" />.</summary>
    public static string AProject(IPageLanguage page) => Get("AProject", page.Current ?? Language.WORKSPACE_DEFAULT);

    /// <summary>What the project called <paramref name="name" /> is called within a sentence, in each language.</summary>
    public static IEnumerable<string> NamedProject(string name) => Language.LISTED.Select(language => string.Format(CultureInfo.InvariantCulture, Get("NamedProject", language), name));

    /// <summary>What <paramref name="section" /> of the project called <paramref name="project" /> is called within a sentence, in each language.</summary>
    public static IEnumerable<string> SectionOfNamedProject(string project, string section) =>
        Language.LISTED.Select(language => string.Format(CultureInfo.InvariantCulture, Get("SectionOfNamedProject", language), project, section));

    private static string Get(string key, Language language) => STRINGS.GetString(key, language.CreateCulture())!;
}
