using TextMateSharp.Grammars;

namespace Hasana.Infrastructure.Highlighting;

/// <summary>The languages that have colours, by every name a code block or a file's extension gives them.</summary>
internal static class CodeLanguages
{
    /// <summary>Names the grammars do not list, each with one they do.</summary>
    public static readonly (string Name, string Known)[] EXTRA_NAMES =
    [
        ("shell", "shellscript"),
        ("console", "shellscript"),
        ("golang", "go"),
        ("config", "xml"),
        ("plist", "xml"),
        ("resx", "xml"),
        ("slnx", "xml"),
        ("cts", "typescript"),
        ("mts", "typescript"),
        ("env", "ini"),
        ("toml", "ini"),
        ("json5", "jsonc"),
        ("jsonl", "json"),
        ("sass", "scss"),
        ("svelte", "html"),
        ("vue", "html"),
        ("glsl", "hlsl"),
    ];

    private static readonly Lazy<Dictionary<string, string>> SCOPES = new(ReadScopes, LazyThreadSafetyMode.PublicationOnly);

    /// <summary>The scope of the grammar for <paramref name="name" />, such as <c>csharp</c>, <c>C#</c> or <c>.cs</c>; null when it has none.</summary>
    public static string? ScopeOf(string name) => SCOPES.Value.GetValueOrDefault(name.TrimStart('.'));

    private static Dictionary<string, string> ReadScopes()
    {
        RegistryOptions options = new(ThemeName.LightPlus);
        Dictionary<string, string> scopes = new(StringComparer.OrdinalIgnoreCase);
        List<Language> languages = options.GetAvailableLanguages();
        foreach (Language language in languages)
            scopes.TryAdd(language.Id, options.GetScopeByLanguageId(language.Id));

        foreach (Language language in languages)
        {
            string scope = scopes[language.Id];
            foreach (string name in (language.Aliases ?? []).Concat((language.Extensions ?? []).Select(extension => extension.TrimStart('.'))))
                scopes.TryAdd(name, scope);
        }

        foreach ((string name, string known) in EXTRA_NAMES)
            scopes.TryAdd(name, scopes[known]);

        return scopes;
    }
}
