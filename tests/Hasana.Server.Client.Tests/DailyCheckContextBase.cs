using AngleSharp.Dom;
using Hasana.Application.DailyChecks;

namespace Hasana.Server.Client.Tests;

/// <summary>The base for tests of the Daily checks on the Slack page.</summary>
public abstract class DailyCheckContextBase : LocalisedContextBase
{
    /// <summary>The words of <paramref name="element" /> with one space between them and without the marks that isolate names.</summary>
    protected static string WordsOf(IElement element) =>
        Plain(string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    protected static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    protected void AnswerChecks(DailyCheckSettings settings) => Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), settings);

    protected void AnswerMissing(params IReadOnlyList<string> missing) => Server.Answer<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), missing);
}
