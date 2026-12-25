using Hasana.Application.Agents;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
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

            made = AgentMadeProject.Of(id, await ChangeSectionsAsync(new AgentSectionsChange(id, project.Sections), cancellationToken));
        }, cancellationToken);
        return made!;
    }

    public async Task<IReadOnlyList<AgentNamed>> ChangeSectionsAsync(AgentSectionsChange change, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            new AgentList(nameof(change.Add), change.Add?.Count),
            new AgentList(nameof(change.Rename), change.Rename?.Count),
            new AgentList(nameof(change.Move), change.Move?.Count));
        List<Section> sections = [];
        await changes.ChangeProjectAsync(change.ProjectId, async () =>
        {
            sections = await db.SectionsOfProject(change.ProjectId).ReadAsync(cancellationToken);
            List<Section> standing = [.. sections];
            foreach (AgentSectionRename rename in change.Rename ?? [])
            {
                RefusalRules.Enforce(new RenameSectionForm { OwnerId = change.ProjectId, SectionId = rename.SectionId, Name = rename.Name });
                standing.Require(rename.SectionId).Rename(rename.Name);
            }

            if (change.Add is { Count: > 0 } names)
            {
                List<Section> added = names.Select(name => NewSection(change.ProjectId, name)).ToList();
                sections.InsertRange(IndexOf(change.AddPlace, sections), added);
                db.Sections.AddRange(added);
            }

            foreach (AgentSectionMove move in change.Move ?? [])
            {
                Section moving = standing.Require(move.SectionId);
                sections.Remove(moving);
                sections.Insert(IndexOf(move.Place, sections), moving);
            }

            PositionedList.Number(sections);
        }, cancellationToken);
        return sections.Select(section => new AgentNamed(section.Id, section.Name)).ToList();
    }

    private async Task<AgentMadeProject> CreateFromTemplateAsync(NewAgentProject project, long templateId, CancellationToken cancellationToken)
    {
        if (project.HasPartOfTemplate)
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
        return AgentMadeProject.From(made, await db.ReadSectionNamesAsync(made.ProjectId, cancellationToken));
    }

    private static Section NewSection(long projectId, string name)
    {
        RefusalRules.Enforce(new NewSectionForm { ProjectId = projectId, Name = name });
        return new Section { ProjectId = projectId, Name = name.Trim() };
    }

    /// <summary>Where <paramref name="place" /> says among <paramref name="sections" />, last for none; refuses with <see cref="Refusal.UnknownSection" /> to go after one that is not a saved one of them.</summary>
    private static int IndexOf(AgentSectionPlace? place, List<Section> sections) => place switch
    {
        { AfterSectionId: { } after } => sections.IndexOf(sections.Where(section => section.Id != default).ToList().Require(after)) + 1,
        { IsAtStart: true } => 0,
        _ => sections.Count,
    };
}
