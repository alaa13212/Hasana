using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words of <paramref name="key" /> with what fills them, from <c>{0}</c> on: text a person typed, a number, or further phrases.</summary>
public sealed class RulePhrase(string key, params object[] arguments)
{
    /// <summary>Whether the words name something the Rule misses.</summary>
    public bool IsFault { get; init; }

    /// <summary>Whether the words, or what fills them, name something the Rule misses.</summary>
    public bool HasFault => IsFault || arguments.OfType<RulePhrase>().Any(phrase => phrase.HasFault);

    /// <summary>The words as a page shows them, typed text isolated and what the Rule misses in red.</summary>
    public RenderFragment Shown(IStringLocalizer<Strings> localizer)
    {
        RenderFragment words = localizer.WithUserText(key, arguments.Select(argument => argument is RulePhrase phrase ? phrase.Shown(localizer) : argument).ToArray());
        if (!IsFault)
            return words;

        return builder =>
        {
            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "class", "rule-fault");
            builder.AddContent(2, words);
            builder.CloseElement();
        };
    }

    /// <summary>The words as plain text, for a name that is typed over.</summary>
    public string Plain(IStringLocalizer<Strings> localizer) =>
        localizer[key, arguments.Select(argument => argument is RulePhrase phrase ? phrase.Plain(localizer) : argument).ToArray()];
}
