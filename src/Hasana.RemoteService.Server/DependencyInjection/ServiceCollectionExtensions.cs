using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.RemoteService.Server.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the server side. Register each interface's implementation, then call the generated
    ///     <c>MapRemoteServices()</c> to map their endpoints.
    /// </summary>
    public static IServiceCollection AddRemoteServiceServer(this IServiceCollection services)
    {
        services.TryAddSingleton<RemoteDispatcher>();
        return services;
    }
}
