using Hasana.Application.Attachments;
using Hasana.Application.Forms;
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
    /// <summary>What a shown picture, audio or video may load: itself only, and no scripts.</summary>
    private const string SHOWN_POLICY = "default-src 'none'; img-src 'self'; media-src 'self'; style-src 'unsafe-inline'";

    /// <summary>What a downloaded file may do when a browser opens it anyway: nothing.</summary>
    private const string DOWNLOAD_POLICY = "default-src 'none'; sandbox";

    /// <summary>
    ///     Maps the addresses under <see cref="AttachmentRoutes.PREFIX" /> that take files in and give them out, open to signed-in people only but for the links that give one file to whoever holds them,
    ///     <see cref="PublicFormRoutes.UPLOAD" />, which only takes files in, from anyone, and <see cref="PublicFormRoutes.PICTURE" />, which gives anyone the pictures of a Public form's introduction.
    /// </summary>
    public static IEndpointRouteBuilder MapAttachments(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/" + AttachmentRoutes.PREFIX);
        group.MapGet("/" + AttachmentRoutes.LINKS + "/{token}", OpenLinkAsync).AllowAnonymous();
        group.RequireAuthorization();
        group.MapPost("/" + AttachmentRoutes.UPLOAD, (Delegate)UploadAsync);
        group.MapGet("/{id:long}", DownloadAsync);
        group.MapGet("/{id:long}/" + AttachmentRoutes.SMALL_COPY, ShowSmallCopyAsync);
        endpoints.MapPost("/" + PublicFormRoutes.UPLOAD, (Delegate)UploadToPublicFormAsync).AllowAnonymous();
        endpoints.MapGet("/" + PublicFormRoutes.PICTURE, ShowPublicFormPictureAsync).AllowAnonymous();
        return endpoints;
    }

    private static Task<IResult> UploadAsync(HttpContext http)
    {
        IAttachmentContentService attachments = http.RequestServices.GetRequiredService<IAttachmentContentService>();
        return TakeInAsync<long>(http, PlaceOf(http.Request.Query) is { } place
            ? () => attachments.AddAsync(new NewAttachment(place, NameOf(http), http.Request.Body, http.Request.ContentLength), http.RequestAborted)
            : null);
    }

    private static Task<IResult> UploadToPublicFormAsync(HttpContext http)
    {
        IPublicFormFileService files = http.RequestServices.GetRequiredService<IPublicFormFileService>();
        return TakeInAsync<string>(http, Guid.TryParse(http.Request.Query[PublicFormRoutes.KEY_PARAMETER], out Guid key)
            ? () => files.AddAsync(new NewPublicFormFile(key, NameOf(http), http.Request.Body, http.Request.ContentLength), http.RequestAborted)
            : null);
    }

    private static async Task<IResult> ShowPublicFormPictureAsync([AsParameters] PublicFormPicture picture, HttpContext http)
    {
        IPublicFormFileService files = http.RequestServices.GetRequiredService<IPublicFormFileService>();
        return Serve(http, await files.FindPictureAsync(picture, http.RequestAborted));
    }

    /// <summary>Answers what <paramref name="add" /> makes of the file sent, or what it is refused for; null for a request that does not say where the file goes.</summary>
    private static async Task<IResult> TakeInAsync<T>(HttpContext http, Func<Task<T>>? add)
    {
        if (!string.Equals(http.Request.ContentType, AttachmentRoutes.UPLOAD_CONTENT_TYPE, StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        if (add is null)
            return Results.BadRequest();

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = null;

        try
        {
            return Results.Json(new RemoteEnvelope { Status = RemoteStatus.Ok, Result = RemoteJson.ToElement(await add()) }, RemoteJson.OPTIONS);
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

    private static string NameOf(HttpContext http) => http.Request.Query[AttachmentRoutes.NAME_PARAMETER].ToString();

    private static async Task<IResult> DownloadAsync(long id, HttpContext http)
    {
        IAttachmentContentService attachments = http.RequestServices.GetRequiredService<IAttachmentContentService>();
        bool isDownload = bool.TryParse(http.Request.Query[AttachmentRoutes.DOWNLOAD_PARAMETER], out bool shouldSave) && shouldSave;
        return Serve(http, await attachments.OpenAsync(id, isDownload, http.RequestAborted));
    }

    private static async Task<IResult> ShowSmallCopyAsync(long id, HttpContext http)
    {
        IAttachmentContentService attachments = http.RequestServices.GetRequiredService<IAttachmentContentService>();
        return Serve(http, await attachments.OpenSmallCopyAsync(id, http.RequestAborted));
    }

    private static async Task<IResult> OpenLinkAsync(string token, HttpContext http)
    {
        IAttachmentLinkService links = http.RequestServices.GetRequiredService<IAttachmentLinkService>();
        return Serve(http, await links.OpenAsync(token, http.RequestAborted));
    }

    /// <summary>The answer that gives <paramref name="file" />: its bytes or a redirect to them, or not found for null.</summary>
    private static IResult Serve(HttpContext http, AttachmentContent? file)
    {
        if (file is null)
            return Results.NotFound();

        IHeaderDictionary headers = http.Response.Headers;
        headers.CacheControl = AttachmentDownload.CACHE_CONTROL;
        if (file.Source is AttachmentSignedLink link)
            return Results.Redirect(link.Address.AbsoluteUri);

        headers.ContentDisposition = file.Disposition;
        headers.XContentTypeOptions = SecurityHeaderValues.NO_SNIFF;
        if (PolicyOf(file.Media) is { } policy)
            headers.ContentSecurityPolicy = policy;

        return Results.Stream(((AttachmentStream)file.Source).Content, file.Media.ContentType, enableRangeProcessing: true);
    }

    /// <summary>What a file of <paramref name="media" /> may do in the browser; null for a PDF.</summary>
    private static string? PolicyOf(AttachmentMedia media)
    {
        if (media.Display == AttachmentDisplay.Download)
            return DOWNLOAD_POLICY;

        if (media.IsPdf)
            return null;

        return media.IsSvg ? SecurityHeaderValues.SANDBOXED_PICTURE : SHOWN_POLICY;
    }

    /// <summary>The place the query names; null when it names nothing a file goes on.</summary>
    private static AttachmentPlace? PlaceOf(IQueryCollection query)
    {
        long? projectId = long.TryParse(query[AttachmentRoutes.PROJECT_PARAMETER], out long project) ? project : null;
        long? formId = long.TryParse(query[AttachmentRoutes.FORM_PARAMETER], out long form) ? form : null;
        long? templateId = long.TryParse(query[AttachmentRoutes.TASK_TEMPLATE_PARAMETER], out long template) ? template : null;
        long? noteId = long.TryParse(query[AttachmentRoutes.PRIVATE_NOTE_PARAMETER], out long note) ? note : null;
        long? goalId = long.TryParse(query[AttachmentRoutes.GOAL_PARAMETER], out long goal) ? goal : null;
        long? projectTemplateId = long.TryParse(query[AttachmentRoutes.PROJECT_TEMPLATE_PARAMETER], out long projectTemplate) ? projectTemplate : null;
        if (!long.TryParse(query[AttachmentRoutes.TASK_PARAMETER], out long taskId) && (projectId ?? formId ?? templateId ?? noteId ?? goalId ?? projectTemplateId) is null)
            return null;

        return new AttachmentPlace
        {
            TaskId = taskId,
            ProjectId = projectId,
            RecordedDecisionId = long.TryParse(query[AttachmentRoutes.RECORDED_DECISION_PARAMETER], out long recordedDecisionId) ? recordedDecisionId : null,
            FormId = formId,
            TaskTemplateId = templateId,
            PrivateNoteId = noteId,
            GoalId = goalId,
            ProjectTemplateId = projectTemplateId,
            IsInText = bool.TryParse(query[AttachmentRoutes.TEXT_PARAMETER], out bool isInText) && isInText,
            IsForComment = bool.TryParse(query[AttachmentRoutes.COMMENT_PARAMETER], out bool isForComment) && isForComment,
            IsForReviewRequest = bool.TryParse(query[AttachmentRoutes.REVIEW_REQUEST_PARAMETER], out bool isForReviewRequest) && isForReviewRequest,
            DeliverableId = long.TryParse(query[AttachmentRoutes.DELIVERABLE_PARAMETER], out long deliverableId) ? deliverableId : null,
            DecisionRequestId = long.TryParse(query[AttachmentRoutes.DECISION_PARAMETER], out long decisionId) ? decisionId : null,
            ExpectedDeliverableId = long.TryParse(query[AttachmentRoutes.EXPECTED_PARAMETER], out long expectedId) ? expectedId : null,
            Round = int.TryParse(query[AttachmentRoutes.ROUND_PARAMETER], out int round) ? round : null,
        };
    }
}
