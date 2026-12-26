using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace Hasana.Server.Apis.Tests;

/// <summary>Sends, reads and takes off attached files over HTTP, as a member's browser does.</summary>
internal sealed class AttachmentCalls(TestWorkspace workspace, TestWorkspace.Member member, HasanaSession? server = null)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HttpClient Client => server is null
        ? workspace.Server.CreateDefaultClient(new CookieContainerHandler(member.Browser))
        : server.CreateDefaultClient(new CookieContainerHandler(member.Browser));

    public IAttachmentService Service => workspace.Server.Api<IAttachmentService>(member.Browser);

    public Task<long> UploadAsync(AttachmentPlace place, string name) => UploadAsync(place, (name, new ByteArrayContent([1, 2, 3])));

    /// <summary>Sends <paramref name="file" /> and gives the id of the attachment, throwing the refusal the answer carries.</summary>
    public async Task<long> UploadAsync(AttachmentPlace place, (string Name, HttpContent Content) file)
    {
        file.Content.Headers.ContentType = new MediaTypeHeaderValue(AttachmentRoutes.UPLOAD_CONTENT_TYPE);
        string address = $"{AttachmentRoutes.UploadPathOf(place)}&{AttachmentRoutes.NAME_PARAMETER}={Uri.EscapeDataString(file.Name)}";
        using HttpResponseMessage response = await Client.PostAsync(address, file.Content, Ct);
        RemoteEnvelope envelope = (await response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, Ct))!;
        if (envelope.Status == RemoteStatus.Error)
            throw new RefusedException(envelope.Error!.Data.Deserialize<Refusal>(RemoteJson.OPTIONS));

        return envelope.Result!.Value.GetInt64();
    }

    public Task<HttpResponseMessage> DownloadAsync(long attachmentId) => Client.GetAsync(AttachmentRoutes.ContentPathOf(attachmentId), Ct);

    public async Task<HttpStatusCode> DownloadStatusAsync(long attachmentId)
    {
        using HttpResponseMessage response = await DownloadAsync(attachmentId);
        return response.StatusCode;
    }
}
