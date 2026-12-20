using Hasana.Domain.Localisation;

namespace Hasana.Server.Client.Localisation;

/// <summary>Names the page's language on every call to the server.</summary>
public sealed class PageLanguageHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.AcceptLanguage.Clear();
        request.Headers.AcceptLanguage.Add(new(Language.Current.Code));
        return base.SendAsync(request, cancellationToken);
    }
}
