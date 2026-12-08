using Hasana.Application.RemoteServices;
using Hasana.RemoteService.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Application.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers every Application interface as a proxy over the HTTP API, for the Blazor client and the tests.
    ///     Needs an <see cref="HttpClient" /> pointed at the server in the container.
    /// </summary>
    public static IServiceCollection AddApplicationClient(this IServiceCollection services) =>
        services.AddRemoteServiceClient().AddRemoteServiceProxies();
}
