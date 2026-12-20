using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Localisation;

/// <summary>The page language outside any browser request, such as in a background job: none.</summary>
internal sealed class NoPageLanguage : IPageLanguage
{
    public Language? Current => null;
}
