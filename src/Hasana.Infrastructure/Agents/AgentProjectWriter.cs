using Hasana.Application.Agents;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentProjectWriter(HasanaDbContext db, IWorkChanges changes, IProjectService projects, IProjectOverviewService overviews, IProjectTemplateService templates, ICurrentSession session) : IAgentProjectWriter
{
    public async Task<AgentMadeProject> CreateProjectAsync(NewAgentProject project, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(project.Sections), project.Sections?.Count), new AgentList(nameof(project.Roles), project.Roles?.Count));
        if (project.TemplateId is { } templateId)
            return await CreateFromTemplateAsync(project, templateId, cancellationToken);

        if (project.Roles is { Count: > 0 })
            throw new RefusedException(Refusal.UnknownTemplateRole);

        AgentMadeProject? made = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            NewProjectForm form = new() { TeamId = project.TeamId, Name = project.Name };
            form.Kind = project.Kind ?? form.Kind;
            form.Visibility = project.Visibility ?? form.Visibility;
            long id = await projects.CreateProjectAsync(form, cancellationToken);
            if (project.OwnerId is { } ownerId)
                await projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = id, PersonId = ownerId }, cancellationToken);

            if (!string.IsNullOrWhiteSpace(project.Description))
                await overviews.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = id, Description = project.Description }, cancellationToken);

            if (project.StartDate is not null || project.TargetFinish is not null)
                await projects.SetDatesAsync(new ProjectDatesForm { ProjectId = id, Start = new DateUpdate(project.StartDate), TargetFinish = new DateUpdate(project.TargetFinish) }, cancellationToken);

            foreach (string name in project.Sections ?? [])
                await projects.AddSectionAsync(new NewSectionForm { ProjectId = id, Name = name }, cancellationToken);

            made = new AgentMadeProject(id, await db.ReadSectionNamesAsync(id, cancellationToken));
        }, cancellationToken);
        return made!;
    }

    public async Task<IReadOnlyList<AgentNamed>> ChangeSectionsAsync(AgentSectionsChange change, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            new AgentList(nameof(change.Add), change.Add?.Count),
            new AgentList(nameof(change.Rename), change.Rename?.Count),
            new AgentList(nameof(change.Move), change.Move?.Count));
        IReadOnlyList<AgentNamed> sections = [];
        await changes.ChangeProjectAsync(change.ProjectId, async () =>
        {
            foreach (AgentSectionRename rename in change.Rename ?? [])
                await projects.RenameSectionAsync(new RenameSectionForm { OwnerId = change.ProjectId, SectionId = rename.SectionId, Name = rename.Name }, cancellationToken);

            AgentSectionPlace place = change.AddPlace ?? new AgentSectionPlace();
            foreach (string name in change.Add ?? [])
            {
                long added = await projects.AddSectionAsync(new NewSectionForm { ProjectId = change.ProjectId, Name = name }, cancellationToken);
                await MoveAsync(change.ProjectId, new AgentSectionMove(added, place), cancellationToken);
                place = new AgentSectionPlace(added);
            }

            foreach (AgentSectionMove move in change.Move ?? [])
                await MoveAsync(change.ProjectId, move, cancellationToken);

            sections = await db.ReadSectionNamesAsync(change.ProjectId, cancellationToken);
        }, cancellationToken);
        return sections;
    }

    private async Task<AgentMadeProject> CreateFromTemplateAsync(NewAgentProject project, long templateId, CancellationToken cancellationToken)
    {
        if (project.Kind is not null || !string.IsNullOrWhiteSpace(project.Description) || project.Visibility is not null || project.Sections is { Count: > 0 })
            throw new RefusedException(Refusal.AgentPartNotWithTemplate);

        ProjectFromTemplate made = await templates.CreateProjectAsync(new ProjectFromTemplateForm
        {
            TemplateId = templateId,
            Name = project.Name,
            TeamId = project.TeamId,
            OwnerId = project.OwnerId ?? session.RequirePersonId(),
            StartDate = project.StartDate,
            TargetFinish = project.TargetFinish,
            Roles = project.Roles ?? [],
        }, cancellationToken);
        return new AgentMadeProject(made.ProjectId, await db.ReadSectionNamesAsync(made.ProjectId, cancellationToken), made);
    }

    /// <summary>Moves a section of the project with <paramref name="projectId" /> to its place among the others as they are now.</summary>
    private async Task MoveAsync(long projectId, AgentSectionMove move, CancellationToken cancellationToken)
    {
        List<long> ids = (await db.ReadSectionNamesAsync(projectId, cancellationToken)).Select(section => section.Id).ToList();
        int from = ids.IndexOf(move.SectionId);
        ids.Remove(move.SectionId);
        int to = move.Place switch
        {
            { AfterSectionId: { } after } => ids.Contains(after) ? ids.IndexOf(after) + 1 : throw new RefusedException(Refusal.UnknownSection),
            { IsAtStart: true } => 0,
            _ => ids.Count,
        };
        await projects.MoveSectionAsync(new MoveSectionForm { OwnerId = projectId, SectionId = move.SectionId, Places = to - from }, cancellationToken);
    }
}
