using System.Net;
using System.Text;
using Hasana.RemoteService.DependencyInjection;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.RemoteService.Tests.RemoteServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.RemoteService.Tests;

public sealed class RemoteServiceTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplication _server = null!;
    private ICalculator _calculator = null!;

    public async ValueTask InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Services.AddRemoteServiceServer();
        builder.Services.AddRemoteExceptionConverter<RefusedExceptionConverter>();
        builder.Services.AddScoped<ICalculator, Calculator>();
        _server = builder.Build();
        _server.MapRemoteServices();
        await _server.StartAsync(Ct);

        ServiceCollection client = new();
        client.AddSingleton(_server.GetTestClient());
        client.AddRemoteServiceClient().AddRemoteExceptionConverter<RefusedExceptionConverter>().AddRemoteServiceProxies();
        _calculator = client.BuildServiceProvider().GetRequiredService<ICalculator>();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task A_call_sends_its_arguments_and_returns_the_result()
    {
        Sum sum = await _calculator.AddAsync(2, 3, Ct);

        Assert.Equal(5, sum.Value);
        Assert.Equal("2 + 3", sum.Expression);
    }

    [Fact]
    public async Task A_domain_exception_reaches_the_caller_as_itself()
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => _calculator.RefuseAsync("Not your team", Ct));

        Assert.Equal("Not your team", refusal.Message);
    }

    [Fact]
    public async Task An_unexpected_exception_reaches_the_caller_as_a_fault_without_its_detail()
    {
        RemoteServiceException fault = await Assert.ThrowsAsync<RemoteServiceException>(() => _calculator.DivideByZeroAsync(Ct));

        Assert.Equal(StatusCodes.Status500InternalServerError, fault.StatusCode);
        Assert.NotNull(fault.CorrelationId);
        Assert.DoesNotContain("Secret server detail", fault.ToString());
    }

    [Fact]
    public async Task A_call_not_sent_as_JSON_is_refused_so_another_site_cannot_post_a_form_to_it()
    {
        using StringContent form = new("[2,3]", Encoding.UTF8, "text/plain");

        HttpResponseMessage response = await _server.GetTestClient().PostAsync("/api/v1/Calculator/Add", form, Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        RemoteEnvelope? envelope = await response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, Ct);
        Assert.Equal(RemoteStatus.Fault, envelope?.Status);
    }

    [Fact]
    public void Endpoints_live_under_the_versioned_prefix_and_keep_their_authorization()
    {
        RouteEndpoint[] endpoints = _server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();

        Assert.Contains(endpoints, endpoint => endpoint.RoutePattern.RawText == "/api/v1/Calculator/Add");
        RouteEndpoint secret = Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText == "/api/v1/Calculator/Secret");
        Assert.Equal("Admins", Assert.Single(secret.Metadata.GetOrderedMetadata<IAuthorizeData>()).Policy);
    }
}
