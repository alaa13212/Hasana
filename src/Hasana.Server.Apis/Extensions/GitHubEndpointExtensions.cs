using Hasana.Application.GitHub;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Extensions;

public static class GitHubEndpointExtensions
{
    private const string EVENT_HEADER = "X-GitHub-Event";
    private const string SIGNATURE_HEADER = "X-Hub-Signature-256";

    /// <summary>The largest delivery GitHub sends.</summary>
    private const int MAX_DELIVERY_BYTES = 25 * 1024 * 1024;

    /// <summary>Maps the address GitHub delivers webhooks to, open to anyone and answering only what the app signed.</summary>
    public static IEndpointRouteBuilder MapGitHubWebhooks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(GitHubRoutes.WEBHOOKS, (Delegate)ReceiveAsync).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> ReceiveAsync(HttpContext http)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = MAX_DELIVERY_BYTES;

        using MemoryStream body = new();
        await http.Request.Body.CopyToAsync(body, http.RequestAborted);
        GitHubDelivery delivery = new(http.Request.Headers[EVENT_HEADER].ToString(), http.Request.Headers[SIGNATURE_HEADER].ToString(), body.ToArray());
        IGitHubWebhooks webhooks = http.RequestServices.GetRequiredService<IGitHubWebhooks>();
        return await webhooks.ReceiveAsync(delivery, http.RequestAborted) ? Results.Accepted() : Results.Unauthorized();
    }
}
