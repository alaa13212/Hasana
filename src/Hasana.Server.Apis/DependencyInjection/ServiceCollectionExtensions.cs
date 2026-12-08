using Hasana.RemoteService.Server.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the versioned HTTP API, the only way in for the Blazor client, the MCP server and tests.
    ///     Map it with the generated <c>MapRemoteServices()</c>.
    /// </summary>
    public static IServiceCollection AddServerApis(this IServiceCollection services) => services.AddRemoteServiceServer();
}
