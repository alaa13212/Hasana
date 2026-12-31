using System.Text;
using Hasana.RemoteService.DependencyInjection;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.RemoteService.Tests.RemoteServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.RemoteService.Tests;

/// <summary>A web server that hosts the calculator, and a client of it.</summary>
internal sealed class CalculatorServer : IAsyncDisposable
{
    /// <summary>The path of an endpoint beside the remote methods, which answers with much JSON.</summary>
    public const string OTHER_ANSWER = "/api/app/other";

    private readonly WebApplication _server;

    public ICalculator Calculator { get; }

    public HttpClient Http { get; }

    public IServiceProvider Services => _server.Services;

    private CalculatorServer(WebApplication server)
    {
        _server = server;
        Http = new HttpClient { BaseAddress = new Uri(server.Urls.Single()) };

        ServiceCollection client = new();
        client.AddSingleton(Http);
        client.AddRemoteServiceClient().AddRemoteExceptionConverter<RefusedExceptionConverter>().AddRemoteServiceProxies();
        Calculator = client.BuildServiceProvider().GetRequiredService<ICalculator>();
    }

    public static async Task<CalculatorServer> StartAsync(CancellationToken cancellationToken)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddRemoteServiceServer();
        builder.Services.AddRemoteExceptionConverter<RefusedExceptionConverter>();
        builder.Services.AddScoped<ICalculator, Calculator>();
        WebApplication server = builder.Build();
        server.UseResponseCompression();
        server.MapRemoteServices();
        server.MapPost(OTHER_ANSWER, () => Results.Json(new string('a', 10_000)));
        await server.StartAsync(cancellationToken);
        return new CalculatorServer(server);
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _server.DisposeAsync();
    }

    /// <summary>Calls <paramref name="method" /> with <paramref name="body" /> as it is.</summary>
    public async Task<HttpResponseMessage> PostAsync(string method, string body)
    {
        using StringContent content = new(body, Encoding.UTF8, "application/json");
        return await Http.PostAsync($"/api/app/Calculator/{method}", content, TestContext.Current.CancellationToken);
    }
}
