using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Extensions;

public static class AttachmentEndpointExtensions
{
    private const string NO_SNIFF = "nosniff";
    private const string NOT_STORED = "private, no-store";

    /// <summary>What a shown picture, audio or video may load: itself only, and no scripts.</summary>
    private const string SHOWN_POLICY = "default-src 'none'; img-src 'self'; media-src 'self'; style-src 'unsafe-inline'";

    /// <summary>What a downloaded file may do when a browser opens it anyway: nothing.</summary>
    private const string DOWNLOAD_POLICY = "default-src 'none'; sandbox";

    /// <summary>Maps the addresses under <see cref="AttachmentRoutes.PREFIX" /> that take files in and give them out, open to signed-in people only.</summary>
    public static IEndpointRouteBuilder MapAttachments(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/" + AttachmentRoutes.PREFIX);
        group.RequireAuthorization();
        group.MapPost("/" + AttachmentRoutes.UPLOAD, (Delegate)UploadAsync);
        group.MapGet("/{id:long}", DownloadAsync);
        return endpoints;
    }

    private static async Task<IResult> UploadAsync(HttpContext http)
    {
        IAttachmentContentService attachments = http.RequestServices.GetRequiredService<IAttachmentContentService>();
        if (!string.Equals(http.Request.ContentType, AttachmentRoutes.UPLOAD_CONTENT_TYPE, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        if (PlaceOf(http.Request.Query) is not { } place)
            return Results.BadRequest();

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = null;

        NewAttachment file = new(place, http.Request.Query[AttachmentRoutes.NAME_PARAMETER].ToString(), http.Request.Body, http.Request.ContentLength);
        try
        {
            long id = await attachments.AddAsync(file, http.RequestAborted);
            return Results.Json(new RemoteEnvelope { Status = RemoteStatus.Ok, Result = RemoteJson.ToElement(id) }, RemoteJson.OPTIONS);
        }
        catch (RefusedException refused)
        {
            foreach (IRemoteExceptionConverter converter in http.RequestServices.GetServices<IRemoteExceptionConverter>())
            {
                if (converter.TryToError(refused, out RemoteError? error))
                    return Results.Json(new RemoteEnvelope { Status = RemoteStatus.Error, Error = error }, RemoteJson.OPTIONS, statusCode: StatusCodes.Status400BadRequest);
            }

            throw;
        }
    }

    private static async Task<IResult> DownloadAsync(long id, HttpContext http)
    {
        IAttachmentContentService attachments = http.RequestServices.GetRequiredService<IAttachmentContentService>();
        if (await attachments.OpenAsync(id, http.RequestAborted) is not { } file)
            return Results.NotFound();

        IHeaderDictionary headers = http.Response.Headers;
        if (file.Source.Link is { } link)
        {
            headers.CacheControl = NOT_STORED;
            return Results.Redirect(link.AbsoluteUri);
        }

        bool isDownloaded = file.Media.Display == AttachmentDisplay.Download;
        headers.ContentDisposition = file.Disposition;
        headers.XContentTypeOptions = NO_SNIFF;
        headers.CacheControl = NOT_STORED;
        if (!file.Media.IsPdf)
            headers.ContentSecurityPolicy = isDownloaded ? DOWNLOAD_POLICY : SHOWN_POLICY;

        return Results.Stream(file.Source.Content!, file.Media.ContentType, enableRangeProcessing: true);
    }

    /// <summary>The place the query names; null when it names no task.</summary>
    private static AttachmentPlace? PlaceOf(IQueryCollection query)
    {
        if (!long.TryParse(query[AttachmentRoutes.TASK_PARAMETER], out long taskId))
            return null;

        return new AttachmentPlace
        {
            TaskId = taskId,
            IsForComment = bool.TryParse(query[AttachmentRoutes.COMMENT_PARAMETER], out bool isForComment) && isForComment,
            DeliverableId = long.TryParse(query[AttachmentRoutes.DELIVERABLE_PARAMETER], out long deliverableId) ? deliverableId : null,
            DecisionRequestId = long.TryParse(query[AttachmentRoutes.DECISION_PARAMETER], out long decisionId) ? decisionId : null,
            Round = int.TryParse(query[AttachmentRoutes.ROUND_PARAMETER], out int round) ? round : null,
        };
    }
}
