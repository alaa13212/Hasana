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
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateProjects(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectTemplateAccess templates,
    ITemplateParts parts,
    IReviewRuleReach reviewRules,
    IVisibility visibility,
    IProjectAccess projects,
    IProjectReaders readers,
    IPortfolioAccess portfolios,
    IProjectOwners owners,
    INoticeProducer notices,
    IPastTargetFinishes pastTargetFinishes,
    IProjectActivityLog activity,
    ITextPictures pictures,
    IMarkdownText markdownText,
    TimeProvider clock) : ITemplateProjects
{
    private const string LABEL_SEPARATOR = " / ";

    public async Task<ProjectFromTemplate> CreateAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ProjectFromTemplate? made = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM project_templates WHERE id = {form.TemplateId} FOR SHARE", cancellationToken);
            ProjectTemplate template = await templates.RequireReadAsync(
                db.ProjectTemplates.AsNoTracking().WithSetup().Include(item => item.Views).Include(item => item.RequiredReviewers).ThenInclude(rule => rule.Person), form.TemplateId, cancellationToken);
            ListLimit.OF_PROJECT_FIELDS.RequireRoom(0, template.Fields.Count);
            await projects.RequireCreateAsync(form.TeamId!.Value, cancellationToken);
            await HoldNamedAsync(form, cancellationToken);
            Project project = await AddProjectAsync(form, template, cancellationToken);
            Dictionary<long, TemplateRoleFill> fills = await RequireFillsAsync(form.Roles, template, cancellationToken);
            (bool hasUsualReviewRules, List<string> leftOutReviewers) = await SetReviewRulesAsync(project, template, cancellationToken);
            SetupCarry carry = new(project, template, await FillAsync(project, template, cancellationToken) with { Fills = fills });
            List<TemplateMemberSummary> members = await AddMembersAsync(project.Id, template.Id, cancellationToken);
            (List<string> leftOutPortfolios, int privateCount) = await JoinPortfoliosAsync(project.Id, template.Id, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            MadeParts madeParts = await parts.MakeAsync(carry, cancellationToken);
            AddViews(carry with { Ids = madeParts.Ids });
            made = ProjectFromTemplate.From(project.Id, new ProjectFromTemplateReadout(members.Where(member => member.IsDeactivated).Select(member => member.Name).ToList(), leftOutPortfolios, privateCount)
            {
                RolePeople = await AddRolesAsync(carry, cancellationToken),
                HasUsualReviewRules = hasUsualReviewRules,
                Reviewers = leftOutReviewers,
                FormsWithoutTeam = madeParts.FormsWithoutTeam,
                RulesToFix = madeParts.RulesToFix,
                PartialTaskTemplates = madeParts.PartialTaskTemplates,
                SkippedRoles = template.Roles.Where(role => !fills.ContainsKey(role.Id)).OrderBy(role => role.Position).Select(role => role.Name).ToList(),
            });
            await changes.SaveSoFarAsync(cancellationToken);
            List<long> memberIds = members.Where(member => !member.IsDeactivated).Select(member => member.PersonId).ToList();
            await notices.ProduceMadeFromTemplateAsync(new MadeFromTemplate(project, memberIds, await pastTargetFinishes.TakeNewsAsync(project, cancellationToken)), cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }, cancellationToken);
        return made!;
    }

    /// <summary>Holds the portfolios of the template <paramref name="form" /> names, then the template's members, the owner and who fills a role.</summary>
    private async Task HoldNamedAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken)
    {
        long[] portfolioIds = await db.ProjectTemplatePortfolios.Where(item => item.ProjectTemplateId == form.TemplateId).Select(item => item.PortfolioId).ToArrayAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM portfolios WHERE id = ANY({portfolioIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        List<long> memberIds = await db.ProjectTemplateMembers.Where(member => member.ProjectTemplateId == form.TemplateId).Select(member => member.PersonId).ToListAsync(cancellationToken);
        await db.HoldPeopleAsync([form.OwnerId!.Value, .. memberIds, .. form.Roles.Select(fill => fill.PersonId).OfType<long>()], cancellationToken);
    }

    private async Task<Project> AddProjectAsync(ProjectFromTemplateForm form, ProjectTemplate template, CancellationToken cancellationToken)
    {
        long teamId = form.TeamId!.Value;
        await owners.RequireAsync(form.OwnerId!.Value, teamId, cancellationToken);
        if (form.StartDate is not null || form.TargetFinish is not null)
            template.Kind.RequireDates();

        form.StartDate.RequireNotAfter(form.TargetFinish);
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

        project.Plan(form.StartDate, form.TargetFinish);
        await changes.AddProjectAsync(project, cancellationToken);
        string description = await pictures.CopyAsync(new TextCopy(TextOwner.ProjectTemplate(template.Id), TextOwner.Project(project.Id), template.Description), cancellationToken);
        project.Describe(StoredText.Of(description, markdownText, cancellationToken));
        activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.Made));
        return project;
    }

    /// <summary>
    ///     Who fills each role of <paramref name="template" /> that <paramref name="fills" /> name somebody for, by its id. Refuses with <see cref="Refusal.UnknownTemplateRole" /> for a role that is not
    ///     its own, and with <see cref="Refusal.InvalidTemplateRoleFill" /> for one filled twice, by a person and a team, or by somebody who is not active or there.
    /// </summary>
    private async Task<Dictionary<long, TemplateRoleFill>> RequireFillsAsync(IReadOnlyList<TemplateRoleFill> fills, ProjectTemplate template, CancellationToken cancellationToken)
    {
        if (fills.Any(fill => template.Roles.TrueForAll(role => role.Id != fill.RoleId)))
            throw new RefusedException(Refusal.UnknownTemplateRole);

        long[] personIds = fills.Select(fill => fill.PersonId).OfType<long>().Distinct().ToArray();
        long[] teamIds = fills.Select(fill => fill.TeamId).OfType<long>().Distinct().ToArray();
        await db.HoldTeamTreeAsync(cancellationToken);
        if (fills.DistinctBy(fill => fill.RoleId).Count() != fills.Count || fills.Any(fill => fill is { PersonId: not null, TeamId: not null })
                                                                         || await db.People.CountAsync(person => personIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != personIds.Length
                                                                         || await db.Teams.InUse().CountAsync(team => teamIds.Contains(team.Id), cancellationToken) != teamIds.Length)
            throw new RefusedException(Refusal.InvalidTemplateRoleFill);

        return fills.Where(fill => fill.IsFilled).ToDictionary(fill => fill.RoleId);
    }

    /// <summary>Gives <paramref name="project" /> the review rules of <paramref name="template" />, without reviewers whose accounts are off, and answers their names; the usual ones stay when the caller may not carry others there.</summary>
    private async Task<(bool HasUsual, List<string> LeftOut)> SetReviewRulesAsync(Project project, ProjectTemplate template, CancellationToken cancellationToken)
    {
        if (template.ReviewRules == ReviewRules.USUAL && template.RequiredReviewers.Count == 0)
            return (false, []);

        if (!await reviewRules.CanCarryAsync(template.TeamId, project.TeamId, cancellationToken))
            return (true, []);

        project.ReviewBy(template.ReviewRules);
        db.ProjectRequiredReviewers.AddRange(template.RequiredReviewers.Where(rule => rule.Person.DeactivatedAt is null).Select(rule => new ProjectRequiredReviewer { ProjectId = project.Id, PersonId = rule.PersonId }));
        return (false, template.RequiredReviewers.Where(rule => rule.Person.DeactivatedAt is not null).OrderBy(rule => rule.Person.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(rule => rule.PersonId).Select(rule => rule.Person.Name).ToList());
    }

    /// <summary>Has each person who fills a role of the template hold it as their Project role, several of them as one, and answers the names of those who may not read the project and so hold none.</summary>
    private async Task<IReadOnlyList<string>> AddRolesAsync(SetupCarry carry, CancellationToken cancellationToken)
    {
        (Project project, ProjectTemplate template, SetupIds ids) = carry;
        ILookup<long, string> labels = template.Roles.Where(role => ids.FillOf(role.Id).PersonId is not null).ToLookup(role => ids.FillOf(role.Id).PersonId!.Value, role => role.Name);
        long[] personIds = labels.Select(held => held.Key).ToArray();
        IReadOnlySet<long> readerIds = await readers.AmongAsync(project, personIds, cancellationToken);
        db.ProjectRoles.AddRange(labels.Where(held => readerIds.Contains(held.Key))
            .Select(held => new ProjectRole { ProjectId = project.Id, PersonId = held.Key, Label = string.Join(LABEL_SEPARATOR, held).CutTo(ProjectRole.MAX_LABEL_LENGTH) }));
        long[] leftOutIds = personIds.Where(id => !readerIds.Contains(id)).ToArray();
        return await db.People.Where(person => leftOutIds.Contains(person.Id)).OrderBy(person => person.Name).ThenBy(person => person.Id).Select(person => person.Name).ToListAsync(cancellationToken);
    }

    /// <summary>Gives <paramref name="project" /> the sections, Custom fields and Tags of <paramref name="template" />, and answers what they are called there.</summary>
    private async Task<SetupIds> FillAsync(Project project, ProjectTemplate template, CancellationToken cancellationToken)
    {
        long projectId = project.Id;
        Dictionary<long, Section> sections = template.Sections.ToDictionary(section => section.Id, section => new Section { ProjectId = projectId, Name = section.Name, Position = section.Position });
        db.Sections.AddRange(sections.Values);
        Dictionary<ProjectTemplateField, CustomField> fields = template.Fields.ToDictionary(field => field, field => new CustomField { ProjectId = projectId, Name = field.Name, Kind = field.Kind, Position = field.Position });
        foreach ((ProjectTemplateField field, CustomField added) in fields)
            added.CopyOptions(field.Options.Select(option => option.Name).ToList());

        db.CustomFields.AddRange(fields.Values);

        long[] tagIds = template.Tags.Select(tag => tag.TagId).ToArray();
        List<Tag> tags = await db.Tags.Where(tag => tagIds.Contains(tag.Id)).ToListAsync(cancellationToken);
        db.ProjectTags.AddRange(tags.Select(tag => new ProjectTag { ProjectId = projectId, Tag = tag }));
        await changes.SaveSoFarAsync(cancellationToken);
        Dictionary<long, long> sectionIds = sections.ToDictionary(pair => pair.Key, pair => pair.Value.Id);
        return new SetupIds(ProjectTemplate.NEW_PROJECT_ID, projectId)
        {
            Sections = sectionIds,
            Fields = fields.ToDictionary(pair => pair.Key.Id, pair => pair.Value.Id),
            Options = fields.SelectMany(pair => pair.Key.Options.Zip(pair.Value.Options)).ToDictionary(pair => pair.First.Id, pair => pair.Second.Id),
            TagIds = tagIds.ToHashSet(),
        };
    }

    /// <summary>Gives the project the views of the template.</summary>
    private void AddViews(SetupCarry carry)
    {
        foreach (SavedView view in carry.Template.Views)
        {
            SavedView copy = view.Copy(carry.Ids);
            copy.ProjectId = carry.Project.Id;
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
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> readable = await db.Portfolios.AsNoTracking().Where(scope.Portfolios).Where(portfolio => wantedIds.Contains(portfolio.Id))
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        IReadOnlySet<long> changeable = await portfolios.ChangeableAmongAsync(readable.Select(portfolio => portfolio.TeamId), cancellationToken);
        db.PortfolioItems.AddRange(readable.Where(portfolio => changeable.Contains(portfolio.TeamId)).Select(portfolio => new PortfolioItem { PortfolioId = portfolio.Id, ProjectId = projectId }));
        return (readable.Where(portfolio => !changeable.Contains(portfolio.TeamId)).Select(portfolio => portfolio.Name).ToList(), wantedIds.Length - readable.Count);
    }
}
