using Hasana.Application.Agents;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Hasana.Server.Apis.Agents;

/// <summary>The address set as <c>Hasana:PublicUrl</c>, else the one set for emails, else the one the request came to.</summary>
internal sealed class HttpHasanaAddress(IConfiguration configuration, IHttpContextAccessor accessor) : IHasanaAddress
{
    private static readonly string[] SETTINGS = ["Hasana:PublicUrl", "Hasana:Email:PublicUrl"];

    public string Root => (SETTINGS.Select(key => configuration[key]).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? RequestRoot()).TrimEnd('/');

    private string RequestRoot()
    {
        HttpRequest request = accessor.HttpContext?.Request ?? throw new InvalidOperationException("Set Hasana__PublicUrl to name Hasana outside a request.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
