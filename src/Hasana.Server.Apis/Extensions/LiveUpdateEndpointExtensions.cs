using Hasana.Application.LiveUpdates;
using Hasana.Server.Apis.LiveUpdates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Hasana.Server.Apis.Extensions;

public static class LiveUpdateEndpointExtensions
{
    /// <summary>Maps the live updates hub at <see cref="LiveUpdateMessages.PATH" />, open to signed-in people only.</summary>
    public static IEndpointRouteBuilder MapLiveUpdates(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<ChangesHub>(LiveUpdateMessages.PATH).RequireAuthorization();
        return endpoints;
    }
}
