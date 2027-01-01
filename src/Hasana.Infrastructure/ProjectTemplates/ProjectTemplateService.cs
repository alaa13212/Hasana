using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Templates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;
using TemplateFieldForm = Hasana.Application.ProjectTemplates.TemplateFieldForm;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class ProjectTemplateService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectTemplateAccess templates,
    ITemplateProjects templateProjects,
    ITemplateParts parts,
    IReviewRuleReach reviewRules,
    IVisibility visibility,
    IProjectAccess access,
    IProjectOwners owners,
    ITaskReviewers reviewers,
    IStaleConditions stale,
    IRichText richText,
    ISelfSavedTexts texts,
    ITemplateDescriptionHistory descriptions,
    IReplacedDescriptions replacements,
    ITextPictures pictures,
    IMarkdownText markdownText,
    ICurrentSession session,
    TimeProvider clock) : IProjectTemplateService
{
    public Task<IReadOnlyList<ProjectTemplateSummary>> GetTemplatesAsync(CancellationToken cancellationToken) => SummariesAsync(db.ProjectTemplates, cancellationToken);

    public Task<IReadOnlyList<ProjectTemplateSummary>> GetTeamTemplatesAsync(long teamId, CancellationToken cancellationToken) =>
        SummariesAsync(db.ProjectTemplates.Where(template => template.TeamId == teamId), cancellationToken);

    public async Task<ProjectTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await templates.RequireReadAsync(db.ProjectTemplates.AsNoTracking().WithSetup()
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
            db.ProjectTemplates.Add(template);
            await changes.SaveSoFarAsync(cancellationToken);
            string description = await pictures.CopyAsync(new TextCopy(TextOwner.Project(projectId), TextOwner.ProjectTemplate(template.Id), project.Description), cancellationToken);
            template.Describe(StoredText.Of(description, markdownText, cancellationToken));
            await FillAsync(template, project, cancellationToken);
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

        await templates.ChangeAsync(form.TemplateId, async template =>
        {
            if (template.Version != form.Version)
                throw new RefusedException(Refusal.ProjectTemplateSavedMeanwhile);

            template.Name = form.Name.Trim();
            template.Visibility = form.Visibility;
            template.ProjectVisibility = form.ProjectVisibility;
            template.ShiftMode = form.ShiftMode;
            template.StatusCadence = form.StatusCadence;
            template.MarkChanged(session.RequirePersonId(), clock.GetUtcNow());
            await ReplaceRolesAsync(form, cancellationToken);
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
        StandingText? standing = null;
        await templates.ChangeAsync(form.TemplateId, async template =>
        {
            StoredText owned = TextLimit.OF_DESCRIPTION.RequireFitting(await pictures.OwnAsync(TextOwner.ProjectTemplate(template.Id), description, cancellationToken));
            (string previous, WrittenText written) = (template.Description, WrittenText.From(form, owned));
            standing = await texts.DescribeAsync(template, written, cancellationToken);
            if (!standing.DidChange)
                return;

            template.MarkDescribed(session.RequirePersonId(), clock.GetUtcNow());
            TemplateDescriptionChange? change = await descriptions.RecordAsync(new TemplateDescriptionEdit(template, previous), cancellationToken);
            await replacements.TellAsync(new DescriptionReplacement(template, previous, written, change), cancellationToken);
            await pictures.FollowAsync(TextOwner.ProjectTemplate(template.Id), cancellationToken);
        }, cancellationToken);
        return (await richText.ShowAsync(standing!.Text, canEdit: true, cancellationToken)).AsSaved(standing);
    }

    public Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken) =>
        templates.ChangeAsync(templateId, template =>
        {
            if (session.IsAgent)
                throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);

            template.Delete(session.RequirePersonId(), clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken);

    public async Task<ProjectReviewRules> GetReviewRulesAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await templates.RequireReadAsync(db.ProjectTemplates.AsNoTracking().Include(item => item.RequiredReviewers).ThenInclude(rule => rule.Person), templateId, cancellationToken);
        List<Person> required = template.RequiredReviewers.Select(rule => rule.Person).ToList();
        return ProjectReviewRules.From(template.ReviewRules, new ReviewRulesReadout(required, await reviewers.ReadUnableAsync(template.TeamId, required, cancellationToken), await access.CanLeadAsync(template.TeamId, cancellationToken)));
    }

    public async Task<IReadOnlyList<PersonSummary>> GetReviewerCandidatesAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await templates.RequireReadAsync(db.ProjectTemplates.AsNoTracking(), templateId, cancellationToken);
        return await access.CanLeadAsync(template.TeamId, cancellationToken) ? await reviewers.ReadEligibleAsync(template.TeamId, cancellationToken) : [];
    }

    public async Task SetReviewRulesAsync(TemplateReviewRulesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ReviewRulesForm rules = form.Rules;
        await templates.ChangeAsync(form.TemplateId, async template =>
        {
            if (!await access.CanLeadAsync(template.TeamId, cancellationToken))
                throw new RefusedException(Refusal.ReviewRulesNotAllowed);

            await db.Entry(template).Collection(item => item.RequiredReviewers).LoadAsync(cancellationToken);
            List<long> added = rules.RequiredReviewerIds.Except(template.RequiredReviewers.Select(rule => rule.PersonId)).ToList();
            await reviewers.RequireAbleAsync(new AskedPeople(added, [template.TeamId], Refusal.GuestCannotReview), cancellationToken);

            template.ReviewBy(rules.ToRules());
            template.RequiredReviewers.RemoveAll(rule => !rules.RequiredReviewerIds.Contains(rule.PersonId));
            template.RequiredReviewers.AddRange(added.Select(personId => new ProjectTemplateRequiredReviewer { PersonId = personId }));
            template.MarkDescribed(session.RequirePersonId(), clock.GetUtcNow());
        }, cancellationToken);
    }

    public Task<ProjectFromTemplate> CreateProjectAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken) => templateProjects.CreateAsync(form, cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long teamId, CancellationToken cancellationToken)
    {
        await access.RequireCreateAsync(teamId, cancellationToken);
        return await owners.ReadCandidatesAsync(teamId, cancellationToken);
    }

    /// <summary>Those of <paramref name="among" /> the caller may use, by name.</summary>
    private async Task<IReadOnlyList<ProjectTemplateSummary>> SummariesAsync(IQueryable<ProjectTemplate> among, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await among.Where(scope.ProjectTemplates).OrderBy(template => template.Name).ThenBy(template => template.Id)
            .Select(ProjectTemplateSummary.FROM_TEMPLATE).ToListAsync(cancellationToken);
    }

    private async Task RequireChangeOnTeamAsync(long teamId, CancellationToken cancellationToken)
    {
        await db.RequireTeamInUseAsync(teamId, cancellationToken);

        if (!await access.CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);
    }

    private ProjectTemplate NewTemplate(ProjectTemplatePlaceFormBase form) => new()
    {
        Name = form.Name.Trim(),
        TeamId = form.TeamId!.Value,
        Visibility = form.Visibility,
        CreatedAt = clock.GetUtcNow(),
        CreatedById = session.RequirePersonId(),
    };

    /// <summary>Gives <paramref name="template" /> the sections, Custom fields, Tags, members, portfolios, roles, Forms, Rules, Task templates and views of <paramref name="project" />, and its review rules where the caller may carry them.</summary>
    private async Task FillAsync(ProjectTemplate template, Project project, CancellationToken cancellationToken)
    {
        long projectId = project.Id;
        List<Section> sections = await db.Sections.AsNoTracking().Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);
        template.Sections = sections.Select((section, index) => new ProjectTemplateSection { Name = section.Name, Position = index + 1 }).ToList();
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>().Where(field => field.ProjectId == projectId && !field.IsOffList)
            .OrderBy(field => field.Position).ThenBy(field => field.Id).ToListAsync(cancellationToken);
        ListLimit.OF_TEMPLATE_FIELDS.RequireRoom(0, fields.Count);
        template.Fields = fields.Select((field, index) => new ProjectTemplateField { Name = field.Name, Kind = field.Kind, Position = index + 1, Options = ProjectTemplateFieldOption.ListOf(field.Options.Select(option => option.Name)) }).ToList();
        List<string> labels = await db.ProjectRoles.Where(role => role.ProjectId == projectId).OrderBy(role => role.Label).ThenBy(role => role.PersonId).Select(role => role.Label).ToListAsync(cancellationToken);
        template.Roles = labels.Distinct(StringComparer.OrdinalIgnoreCase).Select((label, index) => new ProjectTemplateRole { Name = label, Position = index + 1 }).ToList();
        List<long> tagIds = await db.ProjectTags.Where(tag => tag.ProjectId == projectId).Select(tag => tag.TagId).ToListAsync(cancellationToken);
        template.Tags = tagIds.Select(tagId => new ProjectTemplateTag { TagId = tagId }).ToList();
        List<long> memberIds = await db.ProjectMembers.Where(member => member.ProjectId == projectId).Select(member => member.PersonId).ToListAsync(cancellationToken);
        template.Members = memberIds.Select(personId => new ProjectTemplateMember { PersonId = personId }).ToList();
        List<long> portfolioIds = await db.PortfolioItems.Where(item => item.ProjectId == projectId).Select(item => item.PortfolioId).ToListAsync(cancellationToken);
        template.Portfolios = portfolioIds.Select(portfolioId => new ProjectTemplatePortfolio { PortfolioId = portfolioId }).ToList();
        if (await reviewRules.CanCarryAsync(project.TeamId, template.TeamId, cancellationToken))
        {
            template.ReviewBy(project.ReviewRules);
            List<long> reviewerIds = await db.ProjectRequiredReviewers.Where(rule => rule.ProjectId == projectId).Select(rule => rule.PersonId).ToListAsync(cancellationToken);
            template.RequiredReviewers = reviewerIds.Select(personId => new ProjectTemplateRequiredReviewer { PersonId = personId }).ToList();
        }

        await changes.SaveSoFarAsync(cancellationToken);
        Dictionary<long, long> sectionIds = sections.Zip(template.Sections).ToDictionary(pair => pair.First.Id, pair => pair.Second.Id);
        SetupIds ids = await parts.KeepAsync(new SetupCarry(project, template, new SetupIds(projectId, ProjectTemplate.NEW_PROJECT_ID)
        {
            Sections = sectionIds,
            Fields = fields.Zip(template.Fields).ToDictionary(pair => pair.First.Id, pair => pair.Second.Id),
            Options = fields.Zip(template.Fields).SelectMany(pair => pair.First.Options.Zip(pair.Second.Options)).ToDictionary(pair => pair.First.Id, pair => pair.Second.Id),
            TagIds = tagIds.ToHashSet(),
        }), cancellationToken);
        List<SavedView> views = await db.SavedViews.AsNoTracking().Where(view => view.Page == SavedViewPage.Project && view.ProjectId == projectId).ToListAsync(cancellationToken);
        foreach (SavedView view in views)
        {
            SavedView copy = view.Copy(ids);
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

    /// <summary>Makes the template's roles those of <paramref name="form" />; a task of its Task templates given to one that goes is given to nobody, and whoever hands over what one that goes was to approve names somebody.</summary>
    private async Task ReplaceRolesAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        List<ProjectTemplateRole> current = await db.ProjectTemplateRoles.Where(role => role.ProjectTemplateId == form.TemplateId).ToListAsync(cancellationToken);
        List<ProjectTemplateRole> kept = new();
        foreach (TemplateRoleAnswer answer in form.Roles)
        {
            ProjectTemplateRole? role = current.Find(item => item.Id == answer.Id && !kept.Contains(item));
            if (role is null)
                db.ProjectTemplateRoles.Add(role = new ProjectTemplateRole { ProjectTemplateId = form.TemplateId });

            kept.Add(role);
            (role.Name, role.Position) = (answer.Name.Trim(), kept.Count);
        }

        List<ProjectTemplateRole> removed = current.Except(kept).ToList();
        long[] removedIds = removed.Select(role => role.Id).ToArray();
        foreach (TaskTemplateTask task in await db.TaskTemplateTasks.Where(task => removedIds.Contains(task.AssigneeRoleId ?? 0)).ToListAsync(cancellationToken))
            task.GiveTo(TemplateAssignee.NOBODY);

        foreach (TemplateExpectedDeliverable expected in await db.TemplateExpectedDeliverables.Where(expected => removedIds.Contains(expected.ApproverRoleId ?? 0)).ToListAsync(cancellationToken))
            expected.NamedApprover = ExpectedApprover.SOMEBODY;

        db.ProjectTemplateRoles.RemoveRange(removed);
    }

    /// <summary>Makes the template's Custom fields those of <paramref name="form" />; one that keeps its id and kind stays the same to whatever names it, and so does an option that keeps its name or its place. The Forms offer the options as they are now.</summary>
    private async Task ReplaceFieldsAsync(ProjectTemplateForm form, CancellationToken cancellationToken)
    {
        List<ProjectTemplateField> current = await db.ProjectTemplateFields.Include(field => field.Options).Where(field => field.ProjectTemplateId == form.TemplateId).ToListAsync(cancellationToken);
        ListLimit.OF_TEMPLATE_FIELDS.RequireRoom(current.Count, form.Fields.Count);
        List<ProjectTemplateField> kept = new();
        foreach (TemplateFieldForm answer in form.Fields)
        {
            ProjectTemplateField? field = current.Find(item => item.Id == answer.Id && item.Kind == answer.Kind && !kept.Contains(item));
            if (field is null)
                db.ProjectTemplateFields.Add(field = new ProjectTemplateField { ProjectTemplateId = form.TemplateId, Kind = answer.Kind });

            kept.Add(field);
            (field.Name, field.Position) = (answer.Name.Trim(), kept.Count);
            ListLimit.OF_FIELD_OPTIONS.RequireRoom(field.Options.Count, answer.OptionNames.Count);
            field.OfferOptions(answer.OptionNames);
        }

        db.ProjectTemplateFields.RemoveRange(current.Except(kept));
        await changes.SaveSoFarAsync(cancellationToken);
        await parts.FollowFieldsAsync(form.TemplateId, kept.Select(field => CustomFieldSummary.From(field.ToCustomField())).ToList(), cancellationToken);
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
        Dictionary<long, CustomFieldKind> fields = await db.ProjectTemplateFields.Where(field => field.ProjectTemplateId == form.TemplateId).ToDictionaryAsync(field => field.Id, field => field.Kind, cancellationToken);
        foreach (TemplateViewForm answer in form.Views)
        {
            answer.Settings.FieldIds = answer.Settings.FieldIds.Intersect(fields.Keys).ToList();
            if (answer.Settings.GroupFieldId is { } groupedBy && (!fields.TryGetValue(groupedBy, out CustomFieldKind kind) || !CustomFieldKindExtensions.GROUPED_KINDS.Contains(kind)))
                answer.Settings.Grouping = TaskGrouping.NONE;

            if (answer.Settings.SortFieldId is { } sortedBy && !fields.ContainsKey(sortedBy))
                answer.Settings.Ordering = TaskOrdering.NONE;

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
