using System.Globalization;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Localisation;

namespace Hasana.Server.Client.Tests;

public sealed class PageLanguageHandlerTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Every_call_names_the_page_language_alone(string code)
    {
        Recording server = new();
        using HttpMessageInvoker http = new(new PageLanguageHandler { InnerHandler = server });
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri("http://localhost/api/app/InboxService/GetItems"));
        request.Headers.AcceptLanguage.ParseAdd("fr-FR, de;q=0.8");
        CultureInfo shown = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Language.Find(code)!.CreateCulture();
            await http.SendAsync(request, TestContext.Current.CancellationToken);
        }
        finally
        {
            CultureInfo.CurrentUICulture = shown;
        }

        Assert.Equal(code, server.AcceptLanguage);
    }

    /// <summary>A server that notes the last call's <c>Accept-Language</c> header.</summary>
    private sealed class Recording : HttpMessageHandler
    {
        public string? AcceptLanguage { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            AcceptLanguage = request.Headers.AcceptLanguage.ToString();
            return Task.FromResult(new HttpResponseMessage());
        }
    }
}
