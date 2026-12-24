using Hasana.Application.Agents;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.Agents;

/// <summary>The address set for the install, else the one the request came to.</summary>
internal sealed class HttpHasanaAddress(IConfiguredAddress configured, IHttpContextAccessor accessor) : IHasanaAddress
{
    public string Root => configured.Root ?? RequestRoot().TrimEnd('/');

    private string RequestRoot()
    {
        HttpRequest request = accessor.HttpContext?.Request ?? throw new InvalidOperationException("Set Hasana__PublicUrl to name Hasana outside a request.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
