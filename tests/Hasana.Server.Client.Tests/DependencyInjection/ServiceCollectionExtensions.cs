using Hasana.Application.DependencyInjection;
using Hasana.RemoteService;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests.DependencyInjection;

internal static class ServiceCollectionExtensions
{
    /// <summary>Registers what an <see cref="ActingComponentBase" /> asks for, with a server that a test replaces when its component calls it.</summary>
    public static IServiceCollection AddActing(this IServiceCollection services) =>
        services.AddServerClient().AddSingleton<IRemoteServiceInvoker>(new FakeRemoteServer()).AddApplicationClient();
}
