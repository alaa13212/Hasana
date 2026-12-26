using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Options;

namespace Hasana.RemoteService.Server;

/// <summary>Compresses the large answers of remote methods marked <see cref="CompressibleAnswer" /> and leaves every other response alone.</summary>
internal sealed class RemoteAnswerCompression(IServiceProvider services, IOptions<ResponseCompressionOptions> options) : IResponseCompressionProvider
{
    private readonly ResponseCompressionProvider _provider = new(services, options);

    public ICompressionProvider? GetCompressionProvider(HttpContext context) => _provider.GetCompressionProvider(context);

    public bool ShouldCompressResponse(HttpContext context) =>
        IsCompressible(context) && context.Features.Get<LargeAnswer>() is not null && _provider.ShouldCompressResponse(context);

    public bool CheckRequestAcceptsCompression(HttpContext context) =>
        IsCompressible(context) && _provider.CheckRequestAcceptsCompression(context);

    private static bool IsCompressible(HttpContext context) => context.GetEndpoint()?.Metadata.GetMetadata<CompressibleAnswer>() is not null;
}
