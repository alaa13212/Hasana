using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.Localisation;

/// <summary>The page's language: the listed language its request accepts most, or null when it accepts none.</summary>
internal sealed class AcceptLanguagePage(IHttpContextAccessor accessor) : IPageLanguage
{
    public Language? Current =>
        accessor.HttpContext?.Request.GetTypedHeaders().AcceptLanguage
            .Where(choice => choice.Quality is not 0)
            .OrderByDescending(choice => choice.Quality ?? 1)
            .Select(choice => Language.FromTag(choice.Value.Value))
            .FirstOrDefault(language => language is not null);
}
