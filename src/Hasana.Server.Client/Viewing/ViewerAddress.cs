using Hasana.Application.Attachments;
using Hasana.Application.Projects;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Viewing;

/// <summary>The addresses that open the Attachment viewer on one file, over the page that holds it.</summary>
public static class ViewerAddress
{
    /// <summary>The query name that holds the id of the file to open.</summary>
    public const string FILE_QUERY = "file";

    /// <summary>The path of the task, Overview tab or Decisions tab that <paramref name="run" /> is on, with its file <paramref name="fileId" /> open.</summary>
    public static string PathOf(AttachmentRun run, long fileId) => $"{PageOf(run)}&{FILE_QUERY}={fileId.ToInvariantString()}";

    private static string PageOf(AttachmentRun run)
    {
        if (run.TaskId is { } taskId)
            return Home.PathOf(taskId);

        long projectId = run.ProjectId!.Value;
        return run.RecordedDecisionId is null ? ProjectLink.OverviewPathOf(projectId) : ProjectLink.DecisionsPathOf(projectId);
    }
}
