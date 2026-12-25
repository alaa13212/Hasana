using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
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
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class ProjectTemplateService(HasanaDbContext db, IWorkChanges changes, ITemplateProjects templateProjects, IVisibility visibility, IProjectAccess access, IProjectOwners owners, IStaleConditions stale, IRichText richText, IMarkdownText markdownText, ICurrentSession session, TimeProvider clock) : IProjectTemplateService
{
    public Task<IReadOnlyList<ProjectTemplateSummary>> GetTemplatesAsync(CancellationToken cancellationToken) => SummariesAsync(db.ProjectTemplates, cancellationToken);

    public Task<IReadOnlyList<ProjectTemplateSummary>> GetTeamTemplatesAsync(long teamId, CancellationToken cancellationToken) =>
        SummariesAsync(db.ProjectTemplates.Where(template => template.TeamId == teamId), cancellationToken);

    public async Task<ProjectTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await RequireReadAsync(db.ProjectTemplates.AsNoTracking().AsSplitQuery().Include(item => item.Team).Include(item => item.Sections).Include(item => item.Fields)
            .Include(item => item.CreatedBy).Include(item => item.ChangedBy), templateId, cancellationToken);
        bool canChange = await access.CanWorkAsync(template.TeamId, cancellationToken);
        (string markdown, string html) = await richText.ShowAsync(template.Description, canChange, cancellationToken);
        List<TagSummary> tags = await db.ProjectTemplateTags.Where(listed => listed.ProjectTemplateId == templateId).Select(listed => listed.Tag)
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id).Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        List<TemplateMemberSummary> members = await db.ProjectTemplateMembers.Where(member => member.ProjectTemplateId == templateId)
            .OrderBy(member => member.Person.Name).ThenBy(member => member.PersonId).Select(TemplateMemberSummary.FROM_MEMBER).ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<ProjectTemplatePortfolio> toJoin = db.ProjectTemplatePortfolios.Where(item => item.ProjectTemplateId == templateId);
        List<Portfolio> readable = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios).Where(portfolio => toJoin.Any(item => item.PortfolioId == portfolio.Id))
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        int privateCount = await toJoin.CountAsync(cancellationToken) - readable.Count;
        return ProjectTemplateDetail.From(template, new ProjectTemplateReadout(markdown, html, tags, await ReadViewsAsync(templateId, cancellationToken), members,
            readable.Select(portfolio => PortfolioSummary.From(portfolio)).ToList(), privateCount, canChange));
    }

    public async Task<long> CreateTemplateAsync(NewProjectTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RequireChangeOnTeamAsync(form.TeamId!.Value, cancellationToken);
        long id = 0;
        await changes.ChangeTogetherAsync(async () =>
        {
            ProjectTemplate template = NewTemplate(form);
            template.Kind = form.Kind;
            template.ShiftMode = Project.DefaultShiftModeOf(form.Kind);
            db.ProjectTemplates.Add(template);
            await changes.SaveSoFarAsync(cancellationToken);
            id = template.Id;
        }, cancellationToken);
        return id;
    }

    public async Task<long> SaveProjectAsTemplateAsync(ProjectAsTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = form.ProjectId;
        long id = 0;
        await db.ChangeHoldingAsync($"SELECT 1 FROM projects WHERE id = {projectId} FOR SHARE", async () =>
        {
            Project project = await access.RequireReadAsync(projectId, cancellationToken);
            await RequireChangeOnTeamAsync(form.TeamId!.Value, cancellationToken);
            ProjectTemplate template = NewTemplate(form);
            template.Kind = project.Kind;
            template.ProjectVisibility = project.Visibility;
            template.ShiftMode = project.ShiftMode;
            template.StatusCadence = project.StatusCadence;
            template.Describe(StoredText.Of(project.Description.WithoutAttachments(cancellationToken), markdownText, cancellationToken));
            db.ProjectTemplates.Add(template);
            await FillAsync(template, projectId, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            id = template.Id;
        });
        return id;
    }

    public async Task ChangeTemplateAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        foreach (TemplateViewForm view in form.Views)
            FilterRules.EnforceTasks(view.Settings.Where);

        if (form.Views.Count(view => view.IsDefault) > 1)
            throw new RefusedException(Refusal.InvalidSavedViewSettings);

        foreach (TemplateFieldForm field in form.Fields)
            field.Kind.RequireOptionsFit(field.OptionNames.Count);

        await ChangeHoldingAsync(form.TemplateId, async template =>
        {
            if (template.Version != form.Version)
                throw new RefusedException(Refusal.ProjectTemplateSavedMeanwhile);

            template.Name = form.Name.Trim();
            template.Visibility = form.Visibility;
            template.ProjectVisibility = form.ProjectVisibility;
            template.ShiftMode = form.ShiftMode;
            template.StatusCadence = form.StatusCadence;
            template.MarkChanged(session.RequirePersonId(), clock.GetUtcNow());
            await ReplaceFieldsAsync(form, cancellationToken);
            await ReplaceTagsAsync(form, cancellationToken);
            await ReplaceMembersAsync(form, cancellationToken);
            await ReplacePortfoliosAsync(form, cancellationToken);
            await ReplaceViewsAsync(form, await ReplaceSectionsAsync(form, cancellationToken), cancellationToken);
        }, cancellationToken);
    }

    public async Task<SavedDescription> DescribeTemplateAsync(ProjectTemplateDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText, cancellationToken);
        string standing = string.Empty;
        int version = 0;
        await ChangeHoldingAsync(form.TemplateId, template =>
        {
            if (template.Describe(description, form.Turn))
                template.MarkDescribed(session.RequirePersonId(), clock.GetUtcNow());

            standing = template.Description;
            version = template.DescriptionVersion;
            return Task.CompletedTask;
        }, cancellationToken);
        return (await richText.ShowAsync(standing, canEdit: true, cancellationToken)).AsSaved(version);
    }

    public Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(templateId, template =>
        {
            db.ProjectTemplates.Remove(template);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<ProjectFromTemplate> CreateProjectAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken) => templateProjects.CreateAsync(form, cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long teamId, CancellationToken cancellationToken)
    {
        await access.RequireCreateAsync(teamId, cancellationToken);
        return await owners.ReadCandidatesAsync(teamId, cancellationToken);
    }

    /// <summary>Those of <paramref name="templates" /> the caller may use, by name.</summary>
    private async Task<IReadOnlyList<ProjectTemplateSummary>> SummariesAsync(IQueryable<ProjectTemplate> templates, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await templates.Where(scope.ProjectTemplates).OrderBy(template => template.Name).ThenBy(template => template.Id)
            .Select(ProjectTemplateSummary.FROM_TEMPLATE).ToListAsync(cancellationToken);
    }

    private async Task<ProjectTemplate> RequireReadAsync(IQueryable<ProjectTemplate> templates, long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await templates.Where(scope.ProjectTemplates).SingleOrDefaultAsync(template => template.Id == templateId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownProjectTemplate);
    }

    private async Task RequireChangeOnTeamAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        if (!await access.CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);
    }

    /// <summary>Runs <paramref name="change" /> on the template with <paramref name="templateId" /> while holding its row, once the caller may change it, then saves.</summary>
    private Task ChangeHoldingAsync(long templateId, Func<ProjectTemplate, Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM project_templates WHERE id = {templateId} FOR UPDATE", async () =>
        {
            ProjectTemplate template = await RequireReadAsync(db.ProjectTemplates, templateId, cancellationToken);
            if (!await access.CanWorkAsync(template.TeamId, cancellationToken))
                throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);

            await change(template);
            await changes.SaveSoFarAsync(cancellationToken);
        });

    private ProjectTemplate NewTemplate(ProjectTemplatePlaceFormBase form) => new()
    {
        Name = form.Name.Trim(),
        TeamId = form.TeamId!.Value,
        Visibility = form.Visibility,
        CreatedAt = clock.GetUtcNow(),
        CreatedById = session.RequirePersonId(),
    };

    /// <summary>Gives <paramref name="template" /> the sections, Custom fields, Tags, members, portfolios and views of the project with <paramref name="projectId" />.</summary>
    private async Task FillAsync(ProjectTemplate template, long projectId, CancellationToken cancellationToken)
    {
        List<Section> sections = await db.Sections.AsNoTracking().Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);
        template.Sections = sections.Select((section, index) => new ProjectTemplateSection { Name = section.Name, Position = index + 1 }).ToList();
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>().Where(field => field.ProjectId == projectId && !field.IsOffList)
            .OrderBy(field => field.Position).ThenBy(field => field.Id).ToListAsync(cancellationToken);
        template.Fields = fields.Select((field, index) => new ProjectTemplateField { Name = field.Name, Kind = field.Kind, Position = index + 1, OptionNames = field.Options.Select(option => option.Name).ToArray() }).ToList();
        List<long> tagIds = await db.ProjectTags.Where(tag => tag.ProjectId == projectId).Select(tag => tag.TagId).ToListAsync(cancellationToken);
        template.Tags = tagIds.Select(tagId => new ProjectTemplateTag { TagId = tagId }).ToList();
        List<long> memberIds = await db.ProjectMembers.Where(member => member.ProjectId == projectId).Select(member => member.PersonId).ToListAsync(cancellationToken);
        template.Members = memberIds.Select(personId => new ProjectTemplateMember { PersonId = personId }).ToList();
        List<long> portfolioIds = await db.PortfolioItems.Where(item => item.ProjectId == projectId).Select(item => item.PortfolioId).ToListAsync(cancellationToken);
        template.Portfolios = portfolioIds.Select(portfolioId => new ProjectTemplatePortfolio { PortfolioId = portfolioId }).ToList();
        await changes.SaveSoFarAsync(cancellationToken);
        Dictionary<long, long> sectionIds = sections.Zip(template.Sections).ToDictionary(pair => pair.First.Id, pair => pair.Second.Id);
        List<SavedView> views = await db.SavedViews.AsNoTracking().Where(view => view.Page == SavedViewPage.Project && view.ProjectId == projectId).ToListAsync(cancellationToken);
        foreach (SavedView view in views)
        {
            SavedView copy = view.Copy(sectionIds);
            copy.SavedAt = clock.GetUtcNow();
            template.Views.Add(copy);
        }
    }

    private async Task<IReadOnlyList<TemplateViewForm>> ReadViewsAsync(long templateId, CancellationToken cancellationToken)
    {
        List<SavedView> views = await db.SavedViews.AsNoTracking().Where(view => view.ProjectTemplateId == templateId)
            .OrderByDescending(view => view.IsDefault).ThenBy(view => view.Name.ToLower()).ThenBy(view => view.Id).ToListAsync(cancellationToken);
        List<FilterGroup?> filters = views.Select(view => FilterAddress.Read(view.FilterText)).ToList();
        if (filters.Exists(filter => filter is not null))
            await stale.MarkInTemplateAsync(filters.OfType<FilterGroup>(), new TemplateBounds(await visibility.GetScopeAsync(cancellationToken), templateId), cancellationToken);

        return views.Zip(filters, TemplateViewForm.From).ToList();
    }

    /// <summary>Makes the template's sections those of <paramref name="form" />, and answers the id of the section that each id in the form now stands for.</summary>
    private async Task<IReadOnlyDictionary<long, long>> ReplaceSectionsAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        List<ProjectTemplateSection> current = await db.ProjectTemplateSections.Where(section => section.ProjectTemplateId == form.TemplateId).ToListAsync(cancellationToken);
        Dictionary<long, ProjectTemplateSection> named = new();
        List<ProjectTemplateSection> kept = new();
        foreach (TemplateSectionAnswer answer in form.Sections)
        {
            ProjectTemplateSection? section = current.SingleOrDefault(item => item.Id == answer.Id && !kept.Contains(item));
            if (section is null)
                db.ProjectTemplateSections.Add(section = new ProjectTemplateSection { ProjectTemplateId = form.TemplateId });

            kept.Add(section);
            section.Name = answer.Name.Trim();
            section.Position = kept.Count;
            if (answer.Id is { } id)
                named.TryAdd(id, section);
        }

        db.ProjectTemplateSections.RemoveRange(current.Except(kept));
        await changes.SaveSoFarAsync(cancellationToken);
        return named.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
    }

    private async Task ReplaceFieldsAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        await db.ProjectTemplateFields.Where(field => field.ProjectTemplateId == form.TemplateId).ExecuteDeleteAsync(cancellationToken);
        db.ProjectTemplateFields.AddRange(form.Fields.Select((field, index) => new ProjectTemplateField
        {
            ProjectTemplateId = form.TemplateId,
            Name = field.Name.Trim(),
            Kind = field.Kind,
            Position = index + 1,
            OptionNames = field.OptionNames.Select(name => name.Trim()).ToArray(),
        }));
    }

    /// <summary>Makes the template's Tags those of <paramref name="form" />, one it adds being the workspace's Tag of that name, made when there is none.</summary>
    private async Task ReplaceTagsAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        List<ProjectTemplateTag> current = await db.ProjectTemplateTags.Include(listed => listed.Tag).Where(listed => listed.ProjectTemplateId == form.TemplateId).ToListAsync(cancellationToken);
        List<Tag> wanted = new();
        foreach (TemplateTagAnswer answer in form.Tags)
        {
            string name = answer.Name.Trim();
            Tag tag = current.SingleOrDefault(listed => listed.TagId == answer.Id)?.Tag
                      ?? await db.Tags.FindOrMakeAsync(name, () => Task.FromResult(wanted.Select(item => item.Colour).ToList()), cancellationToken);
            if (!wanted.Contains(tag))
                wanted.Add(tag);
        }

        db.ProjectTemplateTags.RemoveRange(current.Where(listed => !wanted.Contains(listed.Tag)));
        db.ProjectTemplateTags.AddRange(wanted.Where(tag => current.All(listed => listed.Tag != tag)).Select(tag => new ProjectTemplateTag { ProjectTemplateId = form.TemplateId, Tag = tag }));
    }

    private async Task ReplaceMembersAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        List<ProjectTemplateMember> current = await db.ProjectTemplateMembers.Where(member => member.ProjectTemplateId == form.TemplateId).ToListAsync(cancellationToken);
        Picks picks = new(form.MemberIds, form.ReadMemberIds, current.Select(member => member.PersonId).ToList());
        List<long> added = await AddedAsync(db.People.Where(person => person.DeactivatedAt == null).Select(person => person.Id), picks, cancellationToken)
                           ?? throw new RefusedException(Refusal.UnknownPerson);
        db.ProjectTemplateMembers.RemoveRange(current.Where(member => !form.MemberIds.Contains(member.PersonId)));
        db.ProjectTemplateMembers.AddRange(added.Select(personId => new ProjectTemplateMember { ProjectTemplateId = form.TemplateId, PersonId = personId }));
    }

    /// <summary>Makes the portfolios to join that the caller may read those of <paramref name="form" />, leaving the others.</summary>
    private async Task ReplacePortfoliosAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Portfolio> readable = db.Portfolios.Where(scope.Portfolios);
        IQueryable<ProjectTemplatePortfolio> toJoin = db.ProjectTemplatePortfolios.Where(item => item.ProjectTemplateId == form.TemplateId);
        List<ProjectTemplatePortfolio> current = await toJoin.Where(item => readable.Any(portfolio => portfolio.Id == item.PortfolioId)).ToListAsync(cancellationToken);
        Picks picks = new(form.PortfolioIds, form.ReadPortfolioIds, current.Select(item => item.PortfolioId).ToList());
        List<long> added = await AddedAsync(readable.Select(portfolio => portfolio.Id), picks, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPortfolio);
        db.ProjectTemplatePortfolios.RemoveRange(current.Where(item => !form.PortfolioIds.Contains(item.PortfolioId)));
        db.ProjectTemplatePortfolios.AddRange(added.Select(portfolioId => new ProjectTemplatePortfolio { ProjectTemplateId = form.TemplateId, PortfolioId = portfolioId }));
    }

    private async Task ReplaceViewsAsync(ProjectTemplateForm form, IReadOnlyDictionary<long, long> sectionIds, CancellationToken cancellationToken)
    {
        await db.SavedViews.Where(view => view.ProjectTemplateId == form.TemplateId).ExecuteDeleteAsync(cancellationToken);
        foreach (TemplateViewForm answer in form.Views)
        {
            SavedView view = new() { Name = answer.Name.Trim(), IsDefault = answer.IsDefault, Page = SavedViewPage.Project, ProjectTemplateId = form.TemplateId, SavedAt = clock.GetUtcNow() };
            answer.Settings.WriteTo(view, sectionIds);
            db.SavedViews.Add(view);
        }
    }

    /// <summary>
    ///     The ids of <paramref name="picks" /> to add, all among <paramref name="addable" />: one that is not is left out when the caller read it in the template; null when
    ///     they did not, having picked it themselves.
    /// </summary>
    private static async Task<List<long>?> AddedAsync(IQueryable<long> addable, Picks picks, CancellationToken cancellationToken)
    {
        List<long> missing = picks.Wanted.Except(picks.Held).ToList();
        List<long> added = await addable.Where(id => missing.Contains(id)).ToListAsync(cancellationToken);
        return missing.Except(added).Except(picks.Read).Any() ? null : added;
    }

    /// <summary>The ids a save names, those its caller read in the template, and those the template holds now.</summary>
    private readonly record struct Picks(IReadOnlyList<long> Wanted, IReadOnlyList<long> Read, IReadOnlyList<long> Held);
}
