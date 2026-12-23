using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateProjects(HasanaDbContext db, IWorkChanges changes, IVisibility visibility, IProjectAccess projects, IPortfolioAccess portfolios, IProjectOwners owners, INoticeProducer notices, IPastTargetFinishes pastTargetFinishes, IMarkdownText markdownText, TimeProvider clock) : ITemplateProjects
{
    public async Task<ProjectFromTemplate> CreateAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ProjectFromTemplate? made = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM project_templates WHERE id = {form.TemplateId} FOR SHARE", cancellationToken);
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            ProjectTemplate template = await db.ProjectTemplates.AsNoTracking().AsSplitQuery()
                                           .Include(item => item.Sections).Include(item => item.Fields).Include(item => item.Tags).Include(item => item.Views)
                                           .Where(scope.ProjectTemplates).SingleOrDefaultAsync(item => item.Id == form.TemplateId, cancellationToken)
                                       ?? throw new RefusedException(Refusal.UnknownProjectTemplate);
            Project project = await AddProjectAsync(form, template, cancellationToken);
            await FillAsync(project.Id, template, cancellationToken);
            List<TemplateMemberSummary> members = await AddMembersAsync(project.Id, template.Id, cancellationToken);
            (List<string> leftOutPortfolios, int privateCount) = await JoinPortfoliosAsync(project.Id, template.Id, cancellationToken);
            made = new ProjectFromTemplate(project.Id, members.Where(member => member.IsDeactivated).Select(member => member.Name).ToList(), leftOutPortfolios, privateCount);
            await changes.SaveSoFarAsync(cancellationToken);
            await notices.ProduceMadeFromTemplateAsync(project, members.Where(member => !member.IsDeactivated).Select(member => member.PersonId).ToList(), cancellationToken);
            await pastTargetFinishes.TellIfChangedPastAsync(project, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }, cancellationToken);
        return made!;
    }

    private async Task<Project> AddProjectAsync(ProjectFromTemplateForm form, ProjectTemplate template, CancellationToken cancellationToken)
    {
        long teamId = form.TeamId!.Value;
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        await projects.RequireWorkAsync(teamId, cancellationToken);
        await owners.RequireAsync(form.OwnerId!.Value, teamId, cancellationToken);
        if (template.Kind != ProjectKind.Delivery && (form.StartDate is not null || form.TargetFinish is not null))
            throw new RefusedException(Refusal.ProjectDatesNeedDeliveryProject);

        if (form.StartDate > form.TargetFinish)
            throw new RefusedException(Refusal.ProjectStartAfterTargetFinish);

        DateTimeOffset now = clock.GetUtcNow();
        Project project = new()
        {
            Name = form.Name.Trim(),
            Kind = template.Kind,
            Visibility = template.ProjectVisibility,
            TeamId = teamId,
            OwnerId = form.OwnerId,
            CreatedAt = now,
            StatusCadenceSetAt = now,
            ShiftMode = template.ShiftMode,
        };
        if (template.Kind == ProjectKind.Delivery)
            project.StatusCadence = template.StatusCadence;

        project.Describe(StoredText.Of(template.Description, markdownText));
        project.Plan(form.StartDate, form.TargetFinish);
        await changes.AddProjectAsync(project, cancellationToken);
        return project;
    }

    /// <summary>Gives the project with <paramref name="projectId" /> the sections, Custom fields, Tags and views of <paramref name="template" />.</summary>
    private async Task FillAsync(long projectId, ProjectTemplate template, CancellationToken cancellationToken)
    {
        Dictionary<long, Section> sections = template.Sections.ToDictionary(section => section.Id, section => new Section { ProjectId = projectId, Name = section.Name, Position = section.Position });
        db.Sections.AddRange(sections.Values);
        foreach (ProjectTemplateField field in template.Fields)
        {
            CustomField added = new() { ProjectId = projectId, Name = field.Name, Kind = field.Kind, Position = field.Position };
            added.OfferOptions(field.OptionNames);
            db.CustomFields.Add(added);
        }

        long[] tagIds = template.Tags.Select(tag => tag.TagId).ToArray();
        List<Tag> tags = await db.Tags.Where(tag => tagIds.Contains(tag.Id)).ToListAsync(cancellationToken);
        db.ProjectTags.AddRange(tags.Select(tag => new ProjectTag { ProjectId = projectId, Tag = tag }));
        await changes.SaveSoFarAsync(cancellationToken);
        Dictionary<long, long> sectionIds = sections.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        foreach (SavedView view in template.Views)
        {
            SavedView copy = view.Copy(sectionIds);
            copy.ProjectId = projectId;
            copy.SavedAt = clock.GetUtcNow();
            db.SavedViews.Add(copy);
        }
    }

    /// <summary>Adds the template's active members to the project with <paramref name="projectId" />, and answers all of its members, by name.</summary>
    private async Task<List<TemplateMemberSummary>> AddMembersAsync(long projectId, long templateId, CancellationToken cancellationToken)
    {
        List<TemplateMemberSummary> members = await db.ProjectTemplateMembers.Where(member => member.ProjectTemplateId == templateId)
            .OrderBy(member => member.Person.Name).ThenBy(member => member.PersonId).Select(TemplateMemberSummary.FROM_MEMBER).ToListAsync(cancellationToken);
        db.ProjectMembers.AddRange(members.Where(member => !member.IsDeactivated).Select(member => new ProjectMember { ProjectId = projectId, PersonId = member.PersonId }));
        return members;
    }

    /// <summary>Lists the project with <paramref name="projectId" /> in the template's portfolios the caller may change; the names of the others they may read, and how many they may not.</summary>
    private async Task<(List<string> LeftOut, int PrivateCount)> JoinPortfoliosAsync(long projectId, long templateId, CancellationToken cancellationToken)
    {
        long[] wantedIds = await db.ProjectTemplatePortfolios.Where(item => item.ProjectTemplateId == templateId).Select(item => item.PortfolioId).ToArrayAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM portfolios WHERE id = ANY({wantedIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> readable = await db.Portfolios.AsNoTracking().Where(scope.Portfolios).Where(portfolio => wantedIds.Contains(portfolio.Id))
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        List<string> leftOut = new();
        foreach (Portfolio portfolio in readable)
        {
            if (await portfolios.CanChangeAsync(portfolio.TeamId, cancellationToken))
                db.PortfolioItems.Add(new PortfolioItem { PortfolioId = portfolio.Id, ProjectId = projectId });
            else
                leftOut.Add(portfolio.Name);
        }

        return (leftOut, wantedIds.Length - readable.Count);
    }
}
