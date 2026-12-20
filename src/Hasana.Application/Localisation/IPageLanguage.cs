using Hasana.Domain.Localisation;

namespace Hasana.Application.Localisation;

/// <summary>The language of the page that made the current call.</summary>
public interface IPageLanguage
{
    /// <summary>The page's language, or null when the call names none of the listed languages.</summary>
    Language? Current { get; }
}
