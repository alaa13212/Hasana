using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words of <paramref name="key" /> with what fills them, from <c>{0}</c> on: text a person typed, a number, or further phrases.</summary>
public sealed class RulePhrase(string key, params object[] arguments)
{
    /// <summary>The words as a page shows them, typed text isolated.</summary>
    public RenderFragment Shown(IStringLocalizer<Strings> localizer) =>
        localizer.WithUserText(key, arguments.Select(argument => argument is RulePhrase phrase ? phrase.Shown(localizer) : argument).ToArray());

    /// <summary>The words as plain text, for a name that is typed over.</summary>
    public string Plain(IStringLocalizer<Strings> localizer) =>
        localizer[key, arguments.Select(argument => argument is RulePhrase phrase ? phrase.Plain(localizer) : argument).ToArray()];
}
