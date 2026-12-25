using Hasana.Application.Drafts;
using Hasana.Application.Goals;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Hasana.Server.Client.Browser;

/// <summary>Lets the save of a draft, a description or a Private note finish although the page it was sent from is closed or left.</summary>
public sealed class KeptAliveSaveHandler : DelegatingHandler
{
    /// <summary>The largest save that finishes so, in bytes.</summary>
    public const int MAX_BYTES = 32 * 1024;
    private const string KEEP_ALIVE = "keepalive";

    private static readonly HashSet<string> ROUTES =
    [
        RouteOf(nameof(IDraftService), nameof(IDraftService.SaveDraftAsync)),
        RouteOf(nameof(IFormDraftService), nameof(IFormDraftService.SaveFormDraftAsync)),
        RouteOf(nameof(ITaskService), nameof(ITaskService.DescribeTaskAsync)),
        RouteOf(nameof(ITaskService), nameof(ITaskService.AddToTaskDescriptionAsync)),
        RouteOf(nameof(ITaskService), nameof(ITaskService.LeaveTaskDescriptionAsync)),
        RouteOf(nameof(IProjectOverviewService), nameof(IProjectOverviewService.DescribeProjectAsync)),
        RouteOf(nameof(IProjectOverviewService), nameof(IProjectOverviewService.LeaveProjectDescriptionAsync)),
        RouteOf(nameof(IGoalService), nameof(IGoalService.DescribeAsync)),
        RouteOf(nameof(IGoalService), nameof(IGoalService.LeaveDescriptionAsync)),
        RouteOf(nameof(IProjectTemplateService), nameof(IProjectTemplateService.DescribeTemplateAsync)),
        RouteOf(nameof(ITaskTemplateService), nameof(ITaskTemplateService.DescribeTaskAsync)),
        RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.RenameNoteAsync)),
        RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.DescribeNoteAsync)),
        RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.AddToNoteAsync)),
    ];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is { AbsolutePath: var path } && ROUTES.Contains(path))
        {
            if (request.Content is { } content)
                await content.LoadIntoBufferAsync(cancellationToken);

            if (request.Content is null || request.Content.Headers.ContentLength <= MAX_BYTES)
                request.SetBrowserRequestOption(KEEP_ALIVE, true);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private static string RouteOf(string service, string method) => $"/{RemoteRoutes.PREFIX}/{service[1..]}/{method[..^"Async".Length]}";
}
