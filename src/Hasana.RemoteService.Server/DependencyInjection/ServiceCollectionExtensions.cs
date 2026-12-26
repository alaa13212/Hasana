using System.IO.Compression;
using System.Net.Mime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.RemoteService.Server.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the server side. Register each interface's implementation, then call the generated
    ///     <c>MapRemoteServices()</c> to map their endpoints. <c>UseResponseCompression()</c> compresses their answers, also over HTTPS, and no other response.
    /// </summary>
    public static IServiceCollection AddRemoteServiceServer(this IServiceCollection services)
    {
        services.TryAddSingleton<RemoteDispatcher>();
        services.TryAddSingleton<IResponseCompressionProvider, RemoteAnswerCompression>();
        services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
        return services.AddResponseCompression(ConfigureCompression);
    }

    private static void ConfigureCompression(ResponseCompressionOptions options)
    {
        options.EnableForHttps = true;
        options.MimeTypes = [MediaTypeNames.Application.Json];
        options.Providers.Add<BrotliCompressionProvider>();
        options.Providers.Add<GzipCompressionProvider>();
    }
}
