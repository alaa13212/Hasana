using System.Reflection;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis;

public static class HasanaApi
{
    private static readonly string Version = typeof(HasanaApi).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>Maps the versioned JSON API, the only way in for the Blazor client, the MCP server and tests.</summary>
    public static void MapHasanaApi(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/api/v1");

        v1.MapGet("/about", async (HasanaDbContext db, CancellationToken cancellationToken) =>
            new AboutResponse(Version, (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Last()));
    }
}

/// <param name="Version">The Hasana release serving the request.</param>
/// <param name="Schema">The last migration applied to the database.</param>
public sealed record AboutResponse(string Version, string Schema);
