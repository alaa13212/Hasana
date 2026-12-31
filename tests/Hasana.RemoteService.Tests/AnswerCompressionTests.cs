using System.IO.Compression;
using System.Text;

namespace Hasana.RemoteService.Tests;

public sealed class AnswerCompressionTests : IAsyncLifetime
{
    private const string BROTLI = "br";
    private const string GZIP = "gzip";
    private const string LARGE = "[\"task \",10000]";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CalculatorServer _server = null!;

    public async ValueTask InitializeAsync() => _server = await CalculatorServer.StartAsync(Ct);

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Theory]
    [InlineData("gzip, deflate, br, zstd", BROTLI)]
    [InlineData("gzip", GZIP)]
    public async Task A_large_answer_is_compressed_as_the_caller_accepts_and_says_the_same(string accepted, string expected)
    {
        using HttpResponseMessage plain = await PostAsync(("Calculator/Repeat", LARGE), null);
        using HttpResponseMessage compressed = await PostAsync(("Calculator/Repeat", LARGE), accepted);
        byte[] plainBody = await plain.Content.ReadAsByteArrayAsync(Ct);
        byte[] compressedBody = await compressed.Content.ReadAsByteArrayAsync(Ct);

        Assert.Empty(plain.Content.Headers.ContentEncoding);
        Assert.Equal(expected, Assert.Single(compressed.Content.Headers.ContentEncoding));
        Assert.Equal("Accept-Encoding", Assert.Single(compressed.Headers.Vary));
        Assert.Equal("Accept-Encoding", Assert.Single(plain.Headers.Vary));
        Assert.Equal(plain.Content.Headers.ContentType, compressed.Content.Headers.ContentType);
        Assert.InRange(compressedBody.Length, 1, plainBody.Length / 20);
        Assert.Equal(plainBody, await DecompressAsync(compressedBody, expected));
    }

    [Theory]
    [InlineData("Calculator/RepeatSecret", LARGE)]
    [InlineData("Calculator/Repeat", "[\"task \",10]")]
    [InlineData("Calculator/DivideByZero", "[]")]
    [InlineData("other", "[]")]
    public async Task A_secret_a_small_answer_a_fault_and_an_answer_of_no_remote_method_are_never_compressed(string path, string body)
    {
        using HttpResponseMessage answer = await PostAsync((path, body), BROTLI);

        Assert.Empty(answer.Content.Headers.ContentEncoding);
        Assert.Empty(answer.Headers.Vary);
        Assert.StartsWith(path == "other" ? "\"a" : "{\"status\"", await answer.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    private static async Task<byte[]> DecompressAsync(byte[] body, string encoding)
    {
        using MemoryStream compressed = new(body);
        await using Stream plain = encoding == BROTLI ? new BrotliStream(compressed, CompressionMode.Decompress) : new GZipStream(compressed, CompressionMode.Decompress);
        using MemoryStream read = new();
        await plain.CopyToAsync(read, Ct);
        return read.ToArray();
    }

    private async Task<HttpResponseMessage> PostAsync((string Path, string Body) call, string? acceptEncoding)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, $"/api/app/{call.Path}");
        request.Content = new StringContent(call.Body, Encoding.UTF8, "application/json");
        if (acceptEncoding is not null)
            request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);

        return await _server.Http.SendAsync(request, Ct);
    }
}
