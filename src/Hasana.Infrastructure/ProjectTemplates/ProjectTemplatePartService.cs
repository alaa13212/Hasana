using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Localisation;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Positions;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class ProjectTemplatePartService(
    HasanaDbContext db,
    IProjectTemplateAccess access,
    ITemplateRules rules,
    ITemplateRuleNames ruleNames,
    IRuleActionParts ruleParts,
    IVisibility visibility,
    IRichText richText,
    ITextPictures pictures,
    IMarkdownText markdownText,
    ICurrentSession session,
    IPageLanguage pageLanguage,
    TimeProvider clock) : IProjectTemplatePartService
{
    public async Task<ProjectTemplateParts> GetPartsAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectRules read = await GetRulesAsync(templateId, cancellationToken);
        List<TemplateFormSummary> forms = await InOrder(templateId, ProjectTemplatePartKind.Form).Select(TemplateFormSummary.FROM_PART).ToListAsync(cancellationToken);
        List<TaskTemplateSummary> taskTemplates = await db.TaskTemplates.Where(template => template.ProjectTemplateId == templateId)
            .OrderBy(template => template.Name.ToLower()).ThenBy(template => template.Id).Select(TaskTemplateSummary.FROM_TEMPLATE).ToListAsync(cancellationToken);
        return ProjectTemplateParts.From(new ProjectTemplatePartsReadout(read, forms, taskTemplates));
    }

    public async Task<ProjectRules> GetRulesAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await access.ReadSetupAsync(templateId, cancellationToken);
        return await rules.ReadAsync(template, await access.CanChangePartsAsync(template.TeamId, cancellationToken), cancellationToken);
    }

    public async Task<long> CreateFormAsync(NewTemplateFormForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ProjectTemplatePart? added = null;
        await access.ChangePartsAsync(form.TemplateId, async template =>
        {
            int count = await InOrder(template.Id, ProjectTemplatePartKind.Form).CountAsync(cancellationToken);
            if (count >= Form.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyForms);

            string name = form.Name.Trim();
            FormContentForm content = FormContentForm.ForNew(name, FormStrings.StartingWords(pageLanguage));
            added = new ProjectTemplatePart { ProjectTemplateId = template.Id, Kind = ProjectTemplatePartKind.Form, Name = name, Position = count + 1 };
            added.Save(SaveOf(content));
            db.ProjectTemplateParts.Add(added);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<TemplateFormDetail> GetFormAsync(long partId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await access.ReadSetupAsync(await FindTemplateIdAsync(partId, cancellationToken), cancellationToken);
        if (!await access.CanChangePartsAsync(template.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);

        ProjectTemplatePart part = await db.ProjectTemplateParts.AsNoTracking().Include(item => item.SavedBy)
                                       .SingleOrDefaultAsync(item => item.Id == partId && item.Kind == ProjectTemplatePartKind.Form, cancellationToken)
                                   ?? throw new RefusedException(Refusal.UnknownTemplatePart);
        FormContentForm content = part.Read<FormContentForm>();
        content.FormId = part.Id;
        content.Introduction = await richText.NameForEditingAsync(content.Introduction, cancellationToken);
        TemplateFormReadout readout = new(part, template, content.Target)
        {
            Words = FormStrings.StartingWords(pageLanguage),
            Places = FormTaskPlaces.In(template, template.OwnFields()),
            Teams = await db.Teams.OrderBy(team => team.Name).ThenBy(team => team.Id).Select(FilterChoice.FROM_TEAM).ToListAsync(cancellationToken),
            DeletedTeamName = content.Target.DeletedTeamId is { } deletedId ? await db.GoneTeams.Where(team => team.Id == deletedId).Select(team => team.Name).SingleOrDefaultAsync(cancellationToken) : null,
        };
        return TemplateFormDetail.From(readout, content);
    }

    public async Task<int> SaveFormAsync(TemplateFormContentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        FormContentForm content = form.Content;
        StoredText introduction = TextLimit.OF_FORM_INTRODUCTION.Store(content.Introduction, markdownText, cancellationToken);
        int version = 0;
        await ChangeAsync(content.FormId, async held =>
        {
            ProjectTemplatePart part = held.Part;
            if (part.Kind != ProjectTemplatePartKind.Form)
                throw new RefusedException(Refusal.UnknownTemplatePart);

            if (part.Version != form.Version)
                throw new RefusedException(Refusal.TemplatePartSavedMeanwhile);

            ProjectTemplate template = await access.ReadSetupAsync(part.ProjectTemplateId, cancellationToken);
            content.RequireValid(FormTaskPlaces.In(template, template.OwnFields()));
            if (content.SectionIds().Except(template.Sections.Select(section => section.Id)).Any())
                throw new RefusedException(Refusal.UnknownSection);

            FormTarget before = part.Read<FormContentForm>().Target;
            content.Target = content.Target.After(before);
            if (content.Target != before)
                await RequireTargetAsync(content.Target, template, cancellationToken);
            else if (content.Target.TeamId is { } teamId && !await db.TryHoldTeamAsync(teamId, cancellationToken))
                throw new RefusedException(Refusal.TemplatePartSavedMeanwhile);

            content.Introduction = TextLimit.OF_FORM_INTRODUCTION.RequireFitting(await pictures.OwnAsync(TextOwner.ProjectTemplate(template.Id), introduction, cancellationToken)).Value;
            part.Name = content.Name.Trim();
            part.IsOn &= content.Target.CanBeOffered;
            part.Save(SaveOf(content));
            version = part.Version;
            await pictures.FollowAsync(TextOwner.ProjectTemplate(template.Id), cancellationToken);
        }, cancellationToken);
        return version;
    }

    public async Task<RuleChoices> GetRuleChoicesAsync(long templateId, long? partId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await access.ReadSetupAsync(templateId, cancellationToken);
        if (!await access.CanChangePartsAsync(template.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);

        return await rules.ReadChoicesAsync(template, partId, cancellationToken);
    }

    public async Task<SavedRule> SaveRuleAsync(TemplateRuleForm form, CancellationToken cancellationToken)
    {
        RuleForm rule = form.Rule;
        rule.Holder = RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID);
        RefusalRules.Enforce(form);
        ruleParts.StoreComments(rule.AllActions, cancellationToken);
        ProjectTemplatePart? saved = null;
        await access.ChangePartsAsync(form.TemplateId, async _ =>
        {
            await db.HoldNamedPeopleAsync(rule.NamedPersonIds(), cancellationToken);
            ProjectTemplate template = await access.ReadSetupAsync(form.TemplateId, cancellationToken);
            List<ProjectTemplatePart> held = await InOrder(template.Id, ProjectTemplatePartKind.Rule).ToListAsync(cancellationToken);
            if (rule.RuleId is { } partId)
            {
                saved = held.Find(part => part.Id == partId) ?? throw new RefusedException(Refusal.UnknownRule);
                if (saved.Version != rule.Version)
                    throw new RefusedException(Refusal.RuleSavedMeanwhile);
            }
            else if (held.Count >= Rule.MAX_PER_HOLDER)
                throw new RefusedException(Refusal.TooManyRules);

            await rules.RequireKnownAsync(new TemplateRuleCheck(template, rule, saved is null ? null : rules.ContentOf(saved)), cancellationToken);
            await ruleNames.HideProjectsAsync([rule], cancellationToken);
            if (saved is null)
                db.ProjectTemplateParts.Add(saved = new ProjectTemplatePart { ProjectTemplateId = template.Id, Kind = ProjectTemplatePartKind.Rule, IsOn = true, Position = held.Count + 1 });

            saved.Name = rule.Name.Trim();
            saved.Save(SaveOf(rule));
        }, cancellationToken);
        return SavedRule.From(saved!);
    }

    public Task MovePartAsync(MoveTemplatePartForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.PartId, held =>
        {
            held.Siblings.Move(held.Part, form.Places);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task SwitchPartAsync(TemplatePartSwitchForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.PartId, held =>
        {
            if (form.IsOn && held.Part.Kind == ProjectTemplatePartKind.Form && !held.Part.Read<FormContentForm>().Target.CanBeOffered)
                throw new RefusedException(Refusal.FormNotOfferable);

            held.Part.IsOn = form.IsOn;
            return Task.CompletedTask;
        }, cancellationToken);

    public Task DeletePartAsync(long partId, CancellationToken cancellationToken) =>
        ChangeAsync(partId, held =>
        {
            held.Siblings.Remove(held.Part);
            PositionedList.Number(held.Siblings);
            db.ProjectTemplateParts.Remove(held.Part);
            return pictures.FollowAsync(TextOwner.ProjectTemplate(held.Part.ProjectTemplateId), cancellationToken);
        }, cancellationToken);

    private IQueryable<ProjectTemplatePart> InOrder(long templateId, ProjectTemplatePartKind kind) =>
        db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == templateId && part.Kind == kind).OrderBy(part => part.Position).ThenBy(part => part.Id);

    /// <summary>A save of <paramref name="content" /> by the caller now.</summary>
    private ProjectTemplatePartSave SaveOf<T>(T content) where T : class => new(content.ToPartContent(), session.RequirePersonId(), clock.GetUtcNow());

    /// <summary>The id of the template with the part with <paramref name="partId" />; refuses with <see cref="Refusal.UnknownTemplatePart" /> unless the caller may use it.</summary>
    private async Task<long> FindTemplateIdAsync(long partId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.ProjectTemplates.Where(scope.ProjectTemplates).Where(template => template.Parts.Any(part => part.Id == partId)).Select(template => (long?)template.Id)
            .SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownTemplatePart);
    }

    /// <summary>Changes the part with <paramref name="partId" />, once the caller may change its template, among those of its kind there.</summary>
    private async Task ChangeAsync(long partId, Func<HeldPart, Task> change, CancellationToken cancellationToken) =>
        await access.ChangePartsAsync(await FindTemplateIdAsync(partId, cancellationToken), async template =>
        {
            List<ProjectTemplatePart> held = await db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == template.Id).OrderBy(part => part.Position).ThenBy(part => part.Id).ToListAsync(cancellationToken);
            ProjectTemplatePart part = held.Find(item => item.Id == partId) ?? throw new RefusedException(Refusal.UnknownTemplatePart);
            await change(new HeldPart(part, held.Where(item => item.Kind == part.Kind).ToList()));
        }, cancellationToken);

    /// <summary>Refuses unless a Form of <paramref name="template" /> may send to <paramref name="target" />: a team there is, or a role of the template.</summary>
    private async Task RequireTargetAsync(FormTarget target, ProjectTemplate template, CancellationToken cancellationToken)
    {
        if (target.RoleId is { } roleId && (target.IsNobody || target.TeamId is not null || template.Roles.All(role => role.Id != roleId)))
            throw new RefusedException(Refusal.UnknownTemplateRole);

        if (target.TeamId is { } teamId)
            await db.RequireTeamInUseAsync(teamId, cancellationToken);
    }

    /// <summary>A part to change, and every part of its kind in the template, itself among them, in their order.</summary>
    private readonly record struct HeldPart(ProjectTemplatePart Part, List<ProjectTemplatePart> Siblings);
}
