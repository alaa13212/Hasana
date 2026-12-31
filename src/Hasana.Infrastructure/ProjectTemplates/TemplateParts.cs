using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateParts(
    HasanaDbContext db,
    IWorkChanges changes,
    ITemplateRules templateRules,
    ITemplateRuleNames ruleNames,
    IRuleConditions conditions,
    IRuleActionParts ruleParts,
    IRuleFaults faults,
    ITemplateCopies copies,
    ITextPictures pictures,
    IVisibility visibility,
    IMarkdownText markdownText,
    ICurrentSession session,
    TimeProvider clock) : ITemplateParts
{
    public async Task<SetupIds> KeepAsync(SetupCarry carry, CancellationToken cancellationToken)
    {
        (Project project, ProjectTemplate template, SetupIds ids) = carry;
        List<Form> forms = await db.Forms.AsNoTracking().WithQuestions().Include(form => form.Project.Team).Include(form => form.SavedBy).Where(form => form.ProjectId == project.Id).OrderBy(form => form.Id).ToListAsync(cancellationToken);
        Dictionary<long, ProjectTemplatePart> kept = [];
        IReadOnlyList<string> introductions = await pictures.CopyAsync(forms.Select(form => new TextCopy(TextOwner.Form(form.Id), TextOwner.ProjectTemplate(template.Id), form.Introduction)).ToList(), cancellationToken);
        foreach ((Form form, string introduction) in forms.Zip(introductions))
        {
            FormContentForm content = FormContentForm.From(FormBuilderView.From(new FormBuilderReadout(form, introduction, default, FormTaskPlaces.NONE, [], false, false)));
            content.Follow(ids);
            template.Parts.Add(kept[form.Id] = PartOf(new KeptPart(ProjectTemplatePartKind.Form, form.Name, form.IsOffered), content));
        }

        await changes.SaveSoFarAsync(cancellationToken);
        ids = ids with { Forms = kept.ToDictionary(pair => pair.Key, pair => pair.Value.FormId) };

        List<Rule> rules = await db.Rules.AsNoTracking().Standing().Include(rule => rule.Actions).Where(rule => rule.ProjectId == project.Id)
            .OrderBy(rule => rule.Position).ThenBy(rule => rule.Id).ToListAsync(cancellationToken);
        List<RuleForm> contents = rules.Select(rule => RuleForm.From(RuleView.From(rule), RuleHolder.OfProject(project.Id))).ToList();
        await conditions.FollowAsync(contents.SelectMany(content => content.AllConditions()).ToList(), RuleHolder.OfProject(project.Id), cancellationToken);
        await ruleNames.HideProjectsAsync(contents, cancellationToken);
        foreach ((Rule rule, RuleForm content) in rules.Zip(contents))
        {
            content.Follow(ids);
            template.Parts.Add(PartOf(new KeptPart(ProjectTemplatePartKind.Rule, content.Name, rule.IsOn), content));
        }

        PositionedList.Number(template.Parts.Where(part => part.Kind == ProjectTemplatePartKind.Form));
        PositionedList.Number(template.Parts.Where(part => part.Kind == ProjectTemplatePartKind.Rule));
        await copies.CopyAsync(await db.ReadWithPartsAsync(db.TaskTemplates.Where(held => held.ProjectId == project.Id), cancellationToken), template, cancellationToken);
        return ids;
    }

    public async Task<MadeParts> MakeAsync(SetupCarry carry, CancellationToken cancellationToken)
    {
        (Project project, ProjectTemplate template, SetupIds ids) = carry;
        List<ProjectTemplatePart> parts = await db.ProjectTemplateParts.AsNoTracking().Where(part => part.ProjectTemplateId == template.Id).OrderBy(part => part.Position).ThenBy(part => part.Id)
            .ToListAsync(cancellationToken);
        List<string> formsWithoutTeam = [];
        Dictionary<long, Form> made = [];
        List<KeptForm> forms = parts.Where(part => part.Kind == ProjectTemplatePartKind.Form).Select(part => KeptForm.Of(part, ids)).ToList();
        long[] namedIds = forms.Select(form => form.Content.Target.TeamId).OfType<long>().Distinct().ToArray();
        HashSet<long> teamIds = (await db.Teams.InUse().Where(team => namedIds.Contains(team.Id)).Select(team => team.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach ((ProjectTemplatePart part, FormContentForm content, bool isForSomeone) in forms)
        {
            if (content.Target.TeamId is { } teamId && !teamIds.Contains(teamId))
                content.Target = FormTarget.NOBODY;

            Form form = new() { ProjectId = project.Id };
            form.Write(content);
            form.SendTo(content.Target, project.TeamId);
            form.Offer(part.IsOn);
            form.MarkSaved(session.RequirePersonId(), clock.GetUtcNow());
            db.Forms.Add(form);
            made[part.FormId] = form;
            if (isForSomeone && form.IsAssigningNobody)
                formsWithoutTeam.Add(form.Name);
        }

        await changes.SaveSoFarAsync(cancellationToken);
        List<TextCopy> texts = forms.Select(form => new TextCopy(TextOwner.ProjectTemplate(template.Id), TextOwner.Form(made[form.Part.FormId].Id), form.Content.Introduction)).ToList();
        foreach ((KeptForm form, string introduction) in forms.Zip(await pictures.CopyAsync(texts, cancellationToken)))
            made[form.Part.FormId].Introduce(StoredText.Of(introduction, markdownText, cancellationToken));

        carry = carry with { Ids = ids with { Forms = made.ToDictionary(pair => pair.Key, pair => pair.Value.Id) } };
        IReadOnlyList<string> rulesToFix = await MakeRulesAsync(parts.Where(part => part.Kind == ProjectTemplatePartKind.Rule).ToList(), carry, cancellationToken);
        return new MadeParts(carry.Ids, formsWithoutTeam, rulesToFix, await MakeTaskTemplatesAsync(carry, cancellationToken));
    }

    public async Task FollowFieldsAsync(long templateId, IReadOnlyList<CustomFieldSummary> fields, CancellationToken cancellationToken)
    {
        foreach (ProjectTemplatePart part in await db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == templateId && part.Kind == ProjectTemplatePartKind.Form).ToListAsync(cancellationToken))
        {
            FormContentForm content = part.Read<FormContentForm>();
            string before = content.ToPartContent();
            content.Follow(fields);
            content.DropLostConditions();
            string after = content.ToPartContent();
            if (after != before)
                part.Save(new ProjectTemplatePartSave(after, session.RequirePersonId(), clock.GetUtcNow()));
        }
    }

    private ProjectTemplatePart PartOf<T>(KeptPart kept, T content) where T : class
    {
        ProjectTemplatePart part = new() { Kind = kept.Kind, Name = kept.Name, IsOn = kept.IsOn };
        part.Save(new ProjectTemplatePartSave(content.ToPartContent(), session.RequirePersonId(), clock.GetUtcNow()));
        return part;
    }

    /// <summary>Makes the Rules <paramref name="parts" /> hold, and answers the names of those that name something they cannot use.</summary>
    private async Task<IReadOnlyList<string>> MakeRulesAsync(IReadOnlyList<ProjectTemplatePart> parts, SetupCarry carry, CancellationToken cancellationToken)
    {
        (Project project, ProjectTemplate template, SetupIds ids) = carry;
        DateTimeOffset now = clock.GetUtcNow();
        List<RuleForm> contents = parts.Select(templateRules.ContentOf).ToList();
        SetupIds named = await WithFormsAsync(await WithProjectsAsync(carry, contents, cancellationToken), contents, cancellationToken);
        List<Rule> made = [];
        foreach ((ProjectTemplatePart part, RuleForm content) in parts.Zip(contents))
        {
            content.Follow(named);
            Rule rule = new() { Holder = RuleHolder.OfProject(project.Id) };
            rule.Write(content, now);
            rule.MarkSaved(session.RequirePersonId(), now);
            if (part.IsOn)
                rule.SwitchOn(now);

            made.Add(rule);
        }

        await ruleParts.SeatNewAsync(project.Id, made, cancellationToken);
        foreach (Rule rule in made)
            rule.KeepNamed(RuleUses.ThingsOf(rule, cancellationToken));

        PositionedList.Number(made);
        db.Rules.AddRange(made);
        HashSet<long> roleIds = made.SelectMany(rule => rule.Namings).Where(naming => naming.Thing == RuleThing.Role).Select(naming => naming.ThingId).ToHashSet();
        db.RuleGoneNames.AddRange(template.Roles.Where(role => roleIds.Contains(role.Id))
            .Select(role => new RuleGoneName { Thing = RuleThing.Role, ThingId = role.Id, ProjectId = project.Id, Name = role.Name, RoleFilling = ids.FillOf(role.Id).Filling }));
        await changes.SaveSoFarAsync(cancellationToken);
        foreach ((Rule rule, RuleFindings found) in await faults.FindAsync(made, cancellationToken))
        {
            rule.KeepMissing(found);
            rule.Find(found.Health);
        }

        return made.Where(rule => rule.Health != RuleHealth.Works).Select(rule => rule.Name).ToList();
    }

    /// <summary>The ids of <paramref name="carry" /> with which of the other projects <paramref name="rules" /> name the caller may read, and which of those the team of the project owns.</summary>
    private async Task<SetupIds> WithProjectsAsync(SetupCarry carry, IReadOnlyCollection<RuleForm> rules, CancellationToken cancellationToken)
    {
        (Project made, _, SetupIds ids) = carry;
        long[] namedIds = rules.SelectMany(rule => rule.ProjectIds()).Where(id => id != ids.FromId).Distinct().ToArray();
        if (namedIds.Length == 0)
            return ids;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        var readable = await db.Projects.Where(scope.Projects).Where(project => namedIds.Contains(project.Id)).Select(project => new { project.Id, project.TeamId }).ToListAsync(cancellationToken);
        return ids with
        {
            ReadableProjectIds = readable.Select(project => project.Id).ToHashSet(),
            RuleProjectIds = readable.Where(project => project.TeamId == made.TeamId).Select(project => project.Id).ToHashSet(),
        };
    }

    /// <summary><paramref name="ids" /> with which Forms of other projects that <paramref name="rules" /> name the caller may see named.</summary>
    private async Task<SetupIds> WithFormsAsync(SetupIds ids, IReadOnlyCollection<RuleForm> rules, CancellationToken cancellationToken)
    {
        long[] namedIds = rules.SelectMany(rule => rule.AllConditions().SelectMany(filter => filter.NamedIds(FilterValueType.Form))).Distinct().ToArray();
        if (namedIds.Length == 0)
            return ids;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> nameable = await db.Forms.Where(Form.IsNamedTo(scope)).Where(form => namedIds.Contains(form.Id)).Select(form => form.Id).ToListAsync(cancellationToken);
        return ids with { NameableFormIds = nameable.ToHashSet() };
    }

    /// <summary>Copies the Task templates, each role they assign to or have approve being whoever fills it, and answers the names of those that lost something or have a task that nobody gets although its role is filled.</summary>
    private async Task<IReadOnlyList<string>> MakeTaskTemplatesAsync(SetupCarry carry, CancellationToken cancellationToken)
    {
        (Project project, ProjectTemplate template, SetupIds ids) = carry;
        List<TaskTemplate> held = await db.ReadWithPartsAsync(db.TaskTemplates.Where(item => item.ProjectTemplateId == template.Id), cancellationToken);
        long[] personIds = ids.Fills.Values.Select(fill => fill.PersonId).OfType<long>().ToArray();
        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking().Where(seat => personIds.Contains(seat.PersonId) && seat.Role != TeamRole.Guest).InPlacingOrder(project.TeamId).ToListAsync(cancellationToken);
        HashSet<TaskTemplate> unassigned = [];
        foreach (TaskTemplate taskTemplate in held)
        {
            taskTemplate.ProjectTemplate = template;
            foreach (TemplateExpectedDeliverable expected in taskTemplate.Tasks.SelectMany(task => task.Expected).Where(expected => expected.ApproverKind == ExpectedApproverKind.Role))
                expected.NamedApprover = ApproverOf(expected.ApproverRoleId is { } roleId ? ids.FillOf(roleId) : default);

            foreach (TaskTemplateTask task in taskTemplate.Tasks.Where(task => task.AssigneeKind == TemplateAssigneeKind.Role))
            {
                TemplateRoleFill fill = task.AssigneeRoleId is { } roleId ? ids.FillOf(roleId) : default;
                TemplateAssignee assignee = AssigneeOf(fill, seats);
                task.GiveTo(assignee);
                if (fill.IsFilled && assignee == TemplateAssignee.NOBODY)
                    unassigned.Add(taskTemplate);
            }
        }

        IReadOnlyList<SavedTaskTemplate> copied = await copies.CopyAsync(held, project, cancellationToken);
        return held.Zip(copied).Where(pair => !pair.Second.LeftOut.IsNothing || unassigned.Contains(pair.First)).Select(pair => pair.First.Name).ToList();
    }

    /// <summary>The person or team that fills a role; somebody still to be named for a skipped one.</summary>
    private static ExpectedApprover ApproverOf(TemplateRoleFill fill) =>
        fill.PersonId is { } personId ? ExpectedApprover.Person(personId) : fill.TeamId is { } teamId ? ExpectedApprover.Team(teamId) : ExpectedApprover.SOMEBODY;

    /// <summary>The team that fills a role, or the person in the first team of theirs among <paramref name="seats" />; nobody for a person in none and for a skipped role.</summary>
    private static TemplateAssignee AssigneeOf(TemplateRoleFill fill, List<TeamMembership> seats)
    {
        if (fill.TeamId is { } teamId)
            return TemplateAssignee.Team(teamId);

        return seats.Find(item => item.PersonId == fill.PersonId) is { } seat ? TemplateAssignee.Person(seat.PersonId, seat.TeamId) : TemplateAssignee.NOBODY;
    }

    /// <summary>A Form of a project template, its content as the project made from it needs it, and whether the template has it send to somebody.</summary>
    private readonly record struct KeptForm(ProjectTemplatePart Part, FormContentForm Content, bool IsForSomeone)
    {
        /// <summary>The Form <paramref name="part" /> holds, following <paramref name="ids" />.</summary>
        public static KeptForm Of(ProjectTemplatePart part, SetupIds ids)
        {
            FormContentForm content = part.Read<FormContentForm>();
            bool isForSomeone = !content.Target.IsNobody;
            content.Follow(ids);
            return new KeptForm(part, content, isForSomeone);
        }
    }

    /// <summary>What a project template keeps of a Form or Rule besides its content.</summary>
    private readonly record struct KeptPart(ProjectTemplatePartKind Kind, string Name, bool IsOn);
}
