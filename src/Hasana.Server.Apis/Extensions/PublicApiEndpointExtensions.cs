using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Hasana.Server.Apis.Extensions;

public static class PublicApiEndpointExtensions
{
    private const string PREFIX = "/api/v1";

    /// <summary>Answers every request at <see cref="PREFIX" /> and under it as not found, whatever its method and whoever sends it.</summary>
    public static IEndpointRouteBuilder MapPublicApiAsNotFound(this IEndpointRouteBuilder endpoints)
    {
        endpoints.Map(PREFIX + "/{**rest}", () => Results.NotFound()).AllowAnonymous();
        return endpoints;
    }
}
