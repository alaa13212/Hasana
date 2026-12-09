using Hasana.Server.Client.Localisation;

namespace Hasana.Server.Client.Browser;

/// <summary>The page's root <c>&lt;html&gt;</c> element.</summary>
public interface IBrowserDocument
{
    /// <summary>Sets <c>lang</c> and <c>dir</c> on <c>&lt;html&gt;</c> to <paramref name="language" />.</summary>
    Task SetLanguageAsync(Language language);
}
