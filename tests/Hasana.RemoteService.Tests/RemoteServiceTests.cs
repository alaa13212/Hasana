using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.RemoteService.Tests;

public sealed class RemoteServiceTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CalculatorServer _server = null!;

    public async ValueTask InitializeAsync() => _server = await CalculatorServer.StartAsync(Ct);

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task A_call_sends_its_arguments_and_returns_the_result()
    {
        Sum sum = await _server.Calculator.AddAsync(2, 3, Ct);

        Assert.Equal(5, sum.Value);
        Assert.Equal("2 + 3", sum.Expression);
    }

    [Fact]
    public async Task A_domain_exception_reaches_the_caller_as_itself()
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => _server.Calculator.RefuseAsync("Not your team", Ct));

        Assert.Equal("Not your team", refusal.Message);
    }

    [Fact]
    public async Task An_unexpected_exception_reaches_the_caller_as_a_fault_without_its_detail()
    {
        RemoteServiceException fault = await Assert.ThrowsAsync<RemoteServiceException>(() => _server.Calculator.DivideByZeroAsync(Ct));

        Assert.Equal(StatusCodes.Status500InternalServerError, fault.StatusCode);
        Assert.NotNull(fault.CorrelationId);
        Assert.DoesNotContain("Secret server detail", fault.ToString());
    }

    [Fact]
    public async Task A_call_not_sent_as_JSON_is_refused_so_another_site_cannot_post_a_form_to_it()
    {
        using StringContent form = new("[2,3]", Encoding.UTF8, "text/plain");

        HttpResponseMessage response = await _server.Http.PostAsync("/api/app/Calculator/Add", form, Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        RemoteEnvelope? envelope = await response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, Ct);
        Assert.Equal(RemoteStatus.Fault, envelope?.Status);
    }

    [Theory]
    [InlineData("Add", "[2,3,4]")]
    [InlineData("DivideByZero", "[0]")]
    [InlineData("Add", "[2]")]
    [InlineData("Add", "{}")]
    [InlineData("Add", "[2,3")]
    [InlineData("Add", "[2,3]]")]
    [InlineData("Add", "")]
    public async Task A_call_whose_arguments_are_not_those_of_its_method_is_refused(string method, string body)
    {
        using HttpResponseMessage response = await _server.PostAsync(method, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invalid remote arguments.", (await ReadEnvelopeAsync(response))?.Message);
    }

    [Fact]
    public async Task A_call_anyone_may_make_takes_64_kilobytes_and_not_more()
    {
        string most = new('a', 64 * 1024 - "[\"\"]".Length);

        using HttpResponseMessage taken = await _server.PostAsync("CountLetters", $"[\"{most}\"]");
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => _server.Calculator.CountLettersAsync(most + "a", Ct));

        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        Assert.Equal(RefusedExceptionConverter.TOO_LARGE, refusal.Message);
    }

    [Fact]
    public async Task Other_calls_take_25_megabytes_and_not_more()
    {
        string most = new('a', 25 * 1024 * 1024 - "[\"\"]".Length);

        using HttpResponseMessage taken = await _server.PostAsync("Refuse", $"[\"{most}\"]");
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => _server.Calculator.RefuseAsync(most + "a", Ct));

        Assert.Equal(most, (await ReadEnvelopeAsync(taken))?.Error?.Data.GetString());
        Assert.Equal(RefusedExceptionConverter.TOO_LARGE, refusal.Message);
    }

    [Fact]
    public async Task A_call_over_the_limit_is_answered_as_too_large_when_it_does_not_say_its_size()
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/app/Calculator/CountLetters");
        request.Content = new StringContent($"[\"{new string('a', 100_000)}\"]", Encoding.UTF8, "application/json");
        request.Headers.TransferEncodingChunked = true;

        using HttpResponseMessage response = await _server.Http.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(RemoteStatus.Error, (await ReadEnvelopeAsync(response))?.Status);
    }

    [Theory]
    [InlineData("CountLetters")]
    [InlineData("Refuse")]
    public async Task A_call_far_over_the_limit_still_gets_its_answer(string method)
    {
        using HttpResponseMessage response = await _server.PostAsync(method, $"[\"{new string('a', 28_000_000)}\"]");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_call_a_proxy_refuses_as_too_large_reads_as_too_large()
    {
        using HttpClient http = new(new ProxyThatRefuses());
        http.BaseAddress = new Uri("https://hasana.example/");
        RemoteServiceInvoker invoker = new(http, [new RefusedExceptionConverter()]);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => invoker.InvokeAsync("Calculator/Refuse", [], Ct));

        Assert.Equal(RefusedExceptionConverter.TOO_LARGE, refusal.Message);
    }

    [Fact]
    public void Endpoints_live_under_the_versioned_prefix_and_keep_their_authorization()
    {
        RouteEndpoint[] endpoints = _server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();

        Assert.Contains(endpoints, endpoint => endpoint.RoutePattern.RawText == "/api/app/Calculator/Add");
        RouteEndpoint secret = Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText == "/api/app/Calculator/Secret");
        Assert.Equal("Admins", Assert.Single(secret.Metadata.GetOrderedMetadata<IAuthorizeData>()).Policy);
    }

    private static Task<RemoteEnvelope?> ReadEnvelopeAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, Ct);

    /// <summary>Answers every request as a proxy does whose body limit is too small.</summary>
    private sealed class ProxyThatRefuses : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge) { Content = new StringContent("<html>413</html>", Encoding.UTF8, "text/html") });
    }
}
