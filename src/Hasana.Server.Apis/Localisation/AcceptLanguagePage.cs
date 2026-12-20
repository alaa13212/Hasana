using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Hasana.Server.Apis.Localisation;

/// <summary>The page's language, read from the listed language its request's <c>Accept-Language</c> header prefers most.</summary>
internal sealed class AcceptLanguagePage(IHttpContextAccessor accessor) : IPageLanguage
{
    private const char REGION_SEPARATOR = '-';

    public Language? Current =>
        accessor.HttpContext?.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(choice => choice.Quality ?? 1)
            .Select(LanguageOf)
            .FirstOrDefault(language => language is not null);

    private static Language? LanguageOf(StringWithQualityHeaderValue choice) =>
        Language.Find(choice.Value.Value?.Split(REGION_SEPARATOR)[0].ToLowerInvariant());
}
