using Hasana.Server.Apis.Agents;

namespace Hasana.Server.DependencyInjection;

internal static class ServiceCollectionExtensions
{
    /// <summary>Registers what the host implements for the layers below it.</summary>
    public static IServiceCollection AddServer(this IServiceCollection services) => services.AddSingleton<IRefusalTexts, InterfaceRefusalTexts>();
}
