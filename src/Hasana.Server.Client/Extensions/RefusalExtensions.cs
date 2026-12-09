using Hasana.Application.Refusals;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that explain a <see cref="Refusal" />, read from <see cref="Strings" />.</summary>
public static class RefusalExtensions
{
    private const string REFUSAL_PREFIX = "Refusal";

    /// <summary>The key of <paramref name="refusal" />'s words in <see cref="Strings" />, such as RefusalShortPassword.</summary>
    public static string KeyOf(Refusal refusal) => REFUSAL_PREFIX + refusal;

    /// <summary>What <paramref name="refusal" /> asks the person to change, in the interface language.</summary>
    public static string Explain(this IStringLocalizer<Strings> localizer, Refusal refusal) => localizer[KeyOf(refusal)];
}
