using Hasana.Domain.Extensions;
using Hasana.RemoteService;

namespace Hasana.Application.Attachments;

/// <summary>The addresses that carry the bytes of files, which are not remote service calls.</summary>
public static class AttachmentRoutes
{
    public const string PREFIX = $"{RemoteRoutes.PREFIX}/attachments";

    /// <summary>The route under <see cref="PREFIX" /> a file is sent to, as the body of a POST of <see cref="UPLOAD_CONTENT_TYPE" />.</summary>
    public const string UPLOAD = "files";

    /// <summary>What follows an attachment's address in that of the small copy of its picture.</summary>
    public const string SMALL_COPY = "small";

    /// <summary>The route under <see cref="PREFIX" /> of links that give a file without signing in, before their token.</summary>
    public const string LINKS = "links";

    public const string UPLOAD_CONTENT_TYPE = "application/octet-stream";

    public const string NAME_PARAMETER = "name";

    public const string TASK_PARAMETER = "taskId";

    public const string PROJECT_PARAMETER = "projectId";

    public const string FORM_PARAMETER = "formId";

    public const string TASK_TEMPLATE_PARAMETER = "taskTemplateId";

    public const string PRIVATE_NOTE_PARAMETER = "privateNoteId";

    public const string GOAL_PARAMETER = "goalId";

    public const string PROJECT_TEMPLATE_PARAMETER = "projectTemplateId";

    public const string TEXT_PARAMETER = "isInText";

    public const string RECORDED_DECISION_PARAMETER = "recordedDecisionId";

    public const string COMMENT_PARAMETER = "isForComment";

    public const string REVIEW_REQUEST_PARAMETER = "isForReviewRequest";

    public const string DELIVERABLE_PARAMETER = "deliverableId";

    public const string DECISION_PARAMETER = "decisionRequestId";

    public const string EXPECTED_PARAMETER = "expectedId";

    public const string ROUND_PARAMETER = "round";

    /// <summary>The query name that, set to true, has a file saved instead of shown.</summary>
    public const string DOWNLOAD_PARAMETER = "download";

    /// <summary>The address the file of the attachment with <paramref name="id" /> is read from.</summary>
    public static string ContentPathOf(long id) => $"/{PREFIX}/{id.ToInvariantString()}";

    /// <summary>The address the small copy of the picture of the attachment with <paramref name="id" /> is read from.</summary>
    public static string SmallCopyPathOf(long id) => $"{ContentPathOf(id)}/{SMALL_COPY}";

    /// <summary>The address the file of the attachment with <paramref name="id" /> is saved from, whatever its kind.</summary>
    public static string DownloadPathOf(long id) => $"{ContentPathOf(id)}?{DOWNLOAD_PARAMETER}=true";

    /// <summary>The address of the link with <paramref name="token" />, which gives a file without signing in.</summary>
    public static string LinkPathOf(string token) => $"/{PREFIX}/{LINKS}/{token}";

    /// <summary>The address a file for <paramref name="place" /> is sent to, its name still to be added as <see cref="NAME_PARAMETER" />.</summary>
    public static string UploadPathOf(AttachmentPlace place)
    {
        List<string> parameters = [$"{TASK_PARAMETER}={place.TaskId.ToInvariantString()}"];
        if (place.ProjectId is { } projectId)
            parameters.Add($"{PROJECT_PARAMETER}={projectId.ToInvariantString()}");

        if (place.FormId is { } formId)
            parameters.Add($"{FORM_PARAMETER}={formId.ToInvariantString()}");

        if (place.TaskTemplateId is { } templateId)
            parameters.Add($"{TASK_TEMPLATE_PARAMETER}={templateId.ToInvariantString()}");

        if (place.PrivateNoteId is { } noteId)
            parameters.Add($"{PRIVATE_NOTE_PARAMETER}={noteId.ToInvariantString()}");

        if (place.GoalId is { } goalId)
            parameters.Add($"{GOAL_PARAMETER}={goalId.ToInvariantString()}");

        if (place.ProjectTemplateId is { } projectTemplateId)
            parameters.Add($"{PROJECT_TEMPLATE_PARAMETER}={projectTemplateId.ToInvariantString()}");

        if (place.IsInText)
            parameters.Add($"{TEXT_PARAMETER}=true");

        if (place.RecordedDecisionId is { } recordedDecisionId)
            parameters.Add($"{RECORDED_DECISION_PARAMETER}={recordedDecisionId.ToInvariantString()}");

        if (place.IsForComment)
            parameters.Add($"{COMMENT_PARAMETER}=true");

        if (place.IsForReviewRequest)
            parameters.Add($"{REVIEW_REQUEST_PARAMETER}=true");

        if (place.DeliverableId is { } deliverableId)
            parameters.Add($"{DELIVERABLE_PARAMETER}={deliverableId.ToInvariantString()}");

        if (place.DecisionRequestId is { } decisionId)
            parameters.Add($"{DECISION_PARAMETER}={decisionId.ToInvariantString()}");

        if (place.ExpectedDeliverableId is { } expectedId)
            parameters.Add($"{EXPECTED_PARAMETER}={expectedId.ToInvariantString()}");

        if (place.Round is { } round)
            parameters.Add($"{ROUND_PARAMETER}={round.ToInvariantString()}");

        return $"{PREFIX}/{UPLOAD}?{string.Join('&', parameters)}";
    }
}
