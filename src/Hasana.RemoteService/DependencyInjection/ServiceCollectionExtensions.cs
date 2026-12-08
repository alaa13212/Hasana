using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.RemoteService.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the client transport over the <see cref="HttpClient" /> in the container. Then call the generated
    ///     <c>AddRemoteServiceProxies()</c> of the assembly that declares the interfaces.
    /// </summary>
    public static IServiceCollection AddRemoteServiceClient(this IServiceCollection services)
    {
        services.TryAddScoped<IRemoteServiceInvoker, RemoteServiceInvoker>();
        return services;
    }

    /// <summary>Registers a domain exception converter, on whichever side calls this.</summary>
    public static IServiceCollection AddRemoteExceptionConverter<TConverter>(this IServiceCollection services)
        where TConverter : class, IRemoteExceptionConverter
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IRemoteExceptionConverter, TConverter>());
        return services;
    }
}
