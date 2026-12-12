using System.Net;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserFiles" /> over <c>js/files.js</c>.</summary>
internal sealed class BrowserFiles(IJSRuntime js, NavigationManager navigation, IEnumerable<IRemoteExceptionConverter> converters) : IBrowserFiles
{
    private const string SEND = "send";
    private const string IMPORT = "import";
    private const string MODULE = "./js/files.js";

    public async Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination)
    {
        object request = new
        {
            Address = AttachmentRoutes.UploadPathOf(destination.Place),
            NameParameter = AttachmentRoutes.NAME_PARAMETER,
            ContentType = AttachmentRoutes.UPLOAD_CONTENT_TYPE,
            destination.SizeLimit,
        };
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            Response[]? responses = await module.InvokeAsync<Response[]?>(SEND, source, request);
            return (responses ?? []).Select(Read).ToList();
        }
        catch (JSException)
        {
            return [];
        }
    }

    private SentFile Read(Response response)
    {
        SentFile file = new(response.Name, response.Size);
        if (response.Status == (int)HttpStatusCode.RequestEntityTooLarge)
            return file with { Refusal = Refusal.AttachmentTooLarge };

        if (response.Status == (int)HttpStatusCode.Unauthorized)
        {
            navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);
            return file;
        }

        RemoteEnvelope? envelope = Parse(response.Body);
        if (envelope is { Status: RemoteStatus.Ok, Result: { } id })
            return file with { Id = id.GetInt64() };

        return envelope?.Error is { } error ? file with { Refusal = RefusalOf(error) } : file;
    }

    private static RemoteEnvelope? Parse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<RemoteEnvelope>(body, RemoteJson.OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Refusal? RefusalOf(RemoteError error)
    {
        foreach (IRemoteExceptionConverter converter in converters)
        {
            if (converter.TryToException(error, out Exception? exception) && exception is RefusedException refused)
                return refused.Reason;
        }

        return null;
    }

    /// <summary>What came back for one file.</summary>
    internal sealed record Response(string Name, long Size, int Status, string Body);
}
