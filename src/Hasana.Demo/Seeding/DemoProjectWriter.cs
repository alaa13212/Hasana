using Hasana.Application.Forms;
using Hasana.Application.Likes;
using Hasana.Application.Pins;
using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Demo.Data;
using Hasana.Domain.Forms;
using Hasana.Domain.Likes;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;

namespace Hasana.Demo.Seeding;

/// <summary>Writes a project with its sections, fields, tags, Rules, Forms and Status updates, without its tasks.</summary>
internal sealed class DemoProjectWriter(DemoScript script, DemoProject project)
{
    private readonly DemoThread _thread = new(script, script.Days.MomentOf(script.Data.Day + 1));

    private long Id => script.IdOf(DemoKind.PROJECT, project.Key);

    public void Write()
    {
        Do("make it", async services => script.Keep((DemoKind.PROJECT, project.Key), await services.GetRequiredService<IProjectService>().CreateProjectAsync(new NewProjectForm
        {
            Name = project.Name,
            Kind = project.Kind,
            TeamId = script.IdOf(DemoKind.TEAM, project.Team),
            Visibility = project.Visibility,
            MemberIds = script.IdsOf(DemoKind.PERSON, project.Members),
        }, default)));
        Do("lay it out", LayOutAsync);
        foreach (DemoRule rule in project.Rules)
            Automate($"add the Rule {rule.Name}", services => AddRuleAsync(services, rule));

        foreach (DemoForm form in project.Forms)
            Automate($"add the Form {form.Name}", services => AddFormAsync(services, form));

        script.ReadyAt[project.Key] = _thread.Last;
        foreach (string person in project.PinnedBy)
            _thread.Then(new DemoDeed(person, $"pin {project.Name}", services => services.GetRequiredService<IPinService>().PinAsync(NewPinForm.OfProject(Id), default)));

        foreach (DemoStatusUpdate update in project.Updates.OrderBy(update => update.Day))
            WriteUpdate(update);

        if (project.Closed is not { } closed)
            return;

        _thread.On(closed, new DemoDeed(project.Owner, $"close {project.Name}", async services =>
        {
            IProjectService projects = services.GetRequiredService<IProjectService>();
            if (project.Kind == ProjectKind.Delivery && project.Updates.All(update => update.Value != StatusUpdateValue.Complete))
                await projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Id, IsCompleted = true }, default);
            if (project.IsArchived)
                await projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Id, IsArchived = true }, default);
        }));
    }

    private void Do(string what, Func<IServiceProvider, Task> act) => _thread.On(project.Day, new DemoDeed(project.Owner, $"{project.Name}: {what}", act));

    /// <summary>Does what only a lead or Dispatcher of the project's team may: as the owner when they are one.</summary>
    private void Automate(string what, Func<IServiceProvider, Task> act)
    {
        DemoTeam team = script.TeamOf(project.Team);
        string person = script.CanDispatch(project.Owner, team) ? project.Owner : script.TriagerOf(team);
        _thread.On(project.Day, new DemoDeed(person, $"{project.Name}: {what}", act));
    }

    private long SectionOf(string name) => script.IdOf(DemoKind.SECTION, $"{project.Key}/{name}");

    private long TagOf(string name) => script.IdOf(DemoKind.TAG, $"{project.Key}/{name}");

    private async Task LayOutAsync(IServiceProvider services)
    {
        IProjectService projects = services.GetRequiredService<IProjectService>();
        await projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = Id, PersonId = script.IdOf(DemoKind.PERSON, project.Owner) }, default);
        foreach (string section in project.Sections)
            script.Keep((DemoKind.SECTION, $"{project.Key}/{section}"), await projects.AddSectionAsync(new NewSectionForm { ProjectId = Id, Name = section }, default));

        ICustomFieldService fields = services.GetRequiredService<ICustomFieldService>();
        foreach (DemoField field in project.Fields)
            await fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Id, Name = field.Name, Kind = field.Kind, OptionNames = field.Options ?? [] }, default);

        ITagService tags = services.GetRequiredService<ITagService>();
        foreach (string tag in project.Tags)
            await tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Id, Name = tag }, default);

        foreach (ProjectTagView tag in await tags.GetProjectTagsAsync(Id, default))
            script.Keep((DemoKind.TAG, $"{project.Key}/{tag.Name}"), tag.Id);

        IProjectRoleService roles = services.GetRequiredService<IProjectRoleService>();
        foreach ((string person, string label) in project.Roles)
            await roles.SetRoleAsync(new ProjectRoleForm { ProjectId = Id, PersonId = script.IdOf(DemoKind.PERSON, person), Label = label }, default);

        if (project.Description.Length > 0)
            await services.GetRequiredService<IProjectOverviewService>().DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = Id, Description = project.Description }, default);

        if (project.Start is not null || project.Finish is not null)
        {
            await projects.SetDatesAsync(new ProjectDatesForm
            {
                ProjectId = Id,
                Start = project.Start is { } start ? new DateUpdate(script.Days.DateOf(start)) : null,
                TargetFinish = project.Finish is { } finish ? new DateUpdate(script.Days.DateOf(finish)) : null,
            }, default);
        }

        if (project.Cadence != StatusCadence.Off)
            await services.GetRequiredService<IStatusUpdateService>().SetCadenceAsync(new StatusCadenceForm { ProjectId = Id, Cadence = project.Cadence }, default);
    }

    private void WriteUpdate(DemoStatusUpdate update)
    {
        long id = 0;
        _thread.On(update.Day, new DemoDeed(update.By, $"post \"{update.Title}\" on {project.Name}", async services => id = await services.GetRequiredService<IStatusUpdateService>().PostAsync(
            new NewStatusUpdateForm { ProjectId = Id, Value = update.Value, Title = update.Title, CurrentProgress = update.Progress, NextSteps = update.Next }, default)));
        foreach (string person in update.Likes)
            _thread.Then(new DemoDeed(person, $"like \"{update.Title}\"", services => services.GetRequiredService<ILikeService>().SetLikeAsync(new LikeForm { Kind = LikedKind.StatusUpdate, ItemId = id, IsLiked = true }, default)));

        foreach (DemoNote comment in update.Comments)
        {
            _thread.On(comment.Day, new DemoDeed(comment.By, $"comment on \"{update.Title}\"",
                services => services.GetRequiredService<IStatusUpdateCommentService>().AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = id, Body = comment.Text }, default)));
        }
    }

    private Task AddRuleAsync(IServiceProvider services, DemoRule rule)
    {
        RuleTriggerForm trigger = new();
        trigger.Start(rule.When.Kind, rule.When.Choice);
        trigger.SectionId = rule.When.Section is { } section ? SectionOf(section) : null;
        trigger.TagId = rule.When.Tag is { } tag ? TagOf(tag) : null;
        trigger.Status = rule.When.Status;
        if (rule.When.Days is { } day)
            trigger.Day = new RuleDay(day, RuleDayUnit.Days);

        return services.GetRequiredService<IRuleService>().SaveRuleAsync(new RuleForm { Holder = RuleHolder.OfProject(Id), Name = rule.Name, Trigger = trigger, Actions = rule.Do.Select(ActionOf).ToList() }, default);
    }

    private RuleActionForm ActionOf(DemoRuleAction action)
    {
        RuleActionForm form = new();
        form.Become(action.Kind);
        form.SectionId = action.Section is { } section ? SectionOf(section) : null;
        form.TagId = action.Tag is { } tag ? TagOf(tag) : null;
        form.TeamId = action.Team is { } team ? script.IdOf(DemoKind.TEAM, team) : null;
        form.Status = action.Status;
        form.Comment = action.Comment ?? string.Empty;
        form.FollowerIds = script.IdsOf(DemoKind.PERSON, action.Followers).ToList();
        return form;
    }

    private async Task AddFormAsync(IServiceProvider services, DemoForm form)
    {
        IFormService forms = services.GetRequiredService<IFormService>();
        long id = await forms.CreateFormAsync(new NewFormForm { ProjectId = Id, Name = form.Name }, default);
        script.Keep((DemoKind.FORM, form.Key), id);
        IReadOnlyList<CustomFieldSummary> fields = await services.GetRequiredService<ICustomFieldService>().GetProjectFieldsAsync(Id, default);
        List<FormQuestionForm> questions = new();
        foreach (DemoQuestion question in form.Questions)
            questions.Add(QuestionOf(question, new EarlierQuestions(questions, fields)));

        FormContentForm content = FormContentForm.From(await forms.GetFormAsync(id, default));
        content.Introduction = form.Introduction;
        content.AfterSending = form.AfterSending;
        content.Questions = questions;
        content.SectionId = form.Section is { } section ? SectionOf(section) : null;
        await forms.SaveFormAsync(content, default);
        await forms.SetAudienceAsync(new FormAudienceForm { FormId = id, Audience = form.Audience }, default);
        if (form.IsOffered)
            await forms.SetOfferedAsync(new FormOfferForm { FormId = id, IsOffered = true }, default);
    }

    private static FormQuestionForm QuestionOf(DemoQuestion question, EarlierQuestions earlier)
    {
        FormQuestionForm form = question.Field is { } field ? FormQuestionForm.For(earlier.Fields.First(item => item.Name == field)) : FormQuestionForm.New(question.Kind);
        (form.Label, form.HelpText, form.IsRequired) = (question.Label, question.Help, question.IsRequired);
        if (question.Fills != FormAnswerPlace.Unlinked)
            form.Fill(question.Fills);
        if (question.Options is { } options)
            form.Options = options.Select(option => FormOptionForm.New() with { Name = option }).ToList();
        if (question is { After: { } after, ShownFor: { } shownFor })
        {
            FormQuestionForm shower = earlier.Questions.First(item => item.Label == after);
            form.DependsOn = shower.Key;
            form.ShownFor = shower.Options.Where(option => option.Name == shownFor).Select(option => option.Key).ToList();
        }

        return form;
    }

    /// <summary>What a question may refer to.</summary>
    private readonly record struct EarlierQuestions(IReadOnlyList<FormQuestionForm> Questions, IReadOnlyList<CustomFieldSummary> Fields);
}
