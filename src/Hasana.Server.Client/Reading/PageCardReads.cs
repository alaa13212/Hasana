using Hasana.Application.AccessRequests;
using Hasana.Application.ActivityGrids;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Reading;

/// <summary><see cref="IPageCardReads" /> with the same questions the parts ask.</summary>
internal sealed class PageCardReads(
    IProjectService projects,
    ITeamService teams,
    ICustomFieldService fields,
    ITagService tags,
    IStatusUpdateService updates,
    IAccessRequestService requests,
    IActivityGridService grids) : IPageCardReads
{
    public Task ReadAsync(OpenableAddress address) => address.IsNarrowed ? Task.CompletedTask : (address.Root, address.Id, address.Rest) switch
    {
        (ProjectLink.ROOT, { } projectId, ProjectLink.SETTINGS_SEGMENT) => ReadSettingsAsync(projectId),
        (PortfoliosPage.ROUTE, { } portfolioId, null) => Task.WhenAll(requests.GetHiddenItemsAsync(portfolioId, CancellationToken.None), grids.GetAsync(new ActivityGridQuery { Subject = new ActivityGridSubject(ActivityGridSubjectKind.Portfolio, portfolioId) }, CancellationToken.None)),
        _ => Task.CompletedTask,
    };

    /// <summary>Reads the parts of a project's settings; the fields to copy are refused to a person who may not edit, whose page asks for none.</summary>
    private Task ReadSettingsAsync(long projectId) => Task.WhenAll(
        projects.GetReviewRulesAsync(projectId, CancellationToken.None),
        teams.GetPeopleAsync(CancellationToken.None),
        fields.GetProjectFieldsAsync(projectId, CancellationToken.None),
        fields.GetCloneableFieldsAsync(projectId, CancellationToken.None),
        tags.GetProjectTagsAsync(projectId, CancellationToken.None),
        updates.GetCadenceAsync(projectId, CancellationToken.None));
}
