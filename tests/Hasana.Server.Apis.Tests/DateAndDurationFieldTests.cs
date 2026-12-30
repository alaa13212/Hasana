using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Activity;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using TemplateFieldForm = Hasana.Application.TaskTemplates.TemplateFieldForm;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Custom fields that hold a date or a duration, wherever a project's fields work.</summary>
public sealed class DateAndDurationFieldTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private const int NINETY_MINUTES = 5400;

    private static readonly DateOnly DAY = new(2027, 1, 15);

    private ISavedViewService Views => Cast.Workspace.Server.Api<ISavedViewService>(Cast.Mona.Browser);

    private TaskTemplateCast Templates => new(Cast);

    [Fact]
    public async Task A_task_takes_a_day_and_a_duration_shows_them_in_its_row_and_clears_them()
    {
        (long day, long effort) = await AddFieldsAsync();
        long task = await AddAsync("Sketch");

        await FillAsync(task, (day, effort));

        TaskFieldView[] set = (await ReadAsync(task)).Fields.ToArray();
        Assert.Equal((CustomFieldKind.Date, DAY, null), (set[0].Kind, set[0].Date!.Value, set[0].Seconds));
        Assert.Equal((CustomFieldKind.Duration, null, NINETY_MINUTES), (set[1].Kind, set[1].Date, set[1].Seconds!.Value));
        TaskRow row = await RowAsync(new ProjectQuery { ProjectId = Cast.ProjectId, FieldIds = [day, effort] }, task);
        Assert.Equal((DAY, NINETY_MINUTES), (row.Facets.ValueOf(day)!.Date!.Value, row.Facets.ValueOf(effort)!.Seconds!.Value));

        await SetAsync(new SetFieldValueForm { TaskId = task, FieldId = day });
        await SetAsync(new SetFieldValueForm { TaskId = task, FieldId = effort });

        Assert.Equal([null, null], await ValuesAsync(task));
    }

    [Fact]
    public async Task A_value_of_another_kind_and_a_duration_not_in_whole_minutes_or_too_long_are_refused()
    {
        (long day, long effort) = await AddFieldsAsync();
        long task = await AddAsync("Sketch");

        foreach (SetFieldValueForm form in new SetFieldValueForm[]
                 {
                     new() { FieldId = day, Text = "2027-01-15" },
                     new() { FieldId = day, Seconds = 60 },
                     new() { FieldId = effort, Number = 5 },
                     new() { FieldId = effort, Date = DAY },
                     new() { FieldId = effort, Seconds = 61 },
                     new() { FieldId = effort, Seconds = -60 },
                     new() { FieldId = effort, Seconds = Duration.MAX_SECONDS + 60 },
                 })
        {
            form.TaskId = task;
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue, () => SetAsync(form));
        }

        Assert.Equal([null, null], await ValuesAsync(task));
    }

    [Fact]
    public async Task The_activity_says_what_a_field_was_set_to_with_its_kind()
    {
        (long day, long effort) = await AddFieldsAsync();
        long task = await AddAsync("Sketch");
        await FillAsync(task, (day, effort));
        await SetAsync(new SetFieldValueForm { TaskId = task, FieldId = effort, Seconds = 88200 });

        IReadOnlyList<ActivityView> history = await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Mona.Browser).GetActivityAsync(task, Ct);

        Assert.Contains(history, entry => entry is { Kind: ActivityKind.FieldSet, From: "Ship by", To: "2027-01-15", ValueKind: CustomFieldKind.Date });
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.FieldSet, From: "Effort", Replaced: "1h 30m", To: "24h 30m", ValueKind: CustomFieldKind.Duration });
    }

    [Fact]
    public async Task A_filter_compares_days_and_durations()
    {
        (long day, long effort) = await AddFieldsAsync();
        long shorter = await AddAsync("Short");
        long longer = await AddAsync("Long");
        long empty = await AddAsync("Empty");
        await FillAsync(shorter, (day, effort));
        await SetAsync(new SetFieldValueForm { TaskId = longer, FieldId = day, Date = DAY.AddDays(1) });
        await SetAsync(new SetFieldValueForm { TaskId = longer, FieldId = effort, Seconds = 88200 });

        await AssertFoundAsync(On(DAY, FilterOperator.Is), shorter);
        await AssertFoundAsync(On(DAY, FilterOperator.After), longer);
        await AssertFoundAsync(On(DAY, FilterOperator.OnOrAfter), shorter, longer);
        await AssertFoundAsync(On(null, FilterOperator.IsEmpty), empty);
        await AssertFoundAsync(On(null, FilterOperator.IsNotEmpty), shorter, longer);
        await AssertFoundAsync(Lasting(FilterOperator.Is, "5400"), shorter);
        await AssertFoundAsync(Lasting(FilterOperator.IsNot, "5400"), longer, empty);
        await AssertFoundAsync(Lasting(FilterOperator.AtLeast, "5460"), longer);
        await AssertFoundAsync(Lasting(FilterOperator.AtMost, "88200"), shorter, longer);
        await AssertFoundAsync(Lasting(FilterOperator.IsEmpty), empty);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(Lasting(FilterOperator.Is, "1h 30m")));
    }

    [Fact]
    public async Task A_project_reads_its_tasks_grouped_by_either_and_a_view_and_a_template_keep_it()
    {
        (long day, long effort) = await AddFieldsAsync();
        SavedViewTarget target = new() { Page = SavedViewPage.Project, ProjectId = Cast.ProjectId };

        foreach ((long field, CustomFieldKind kind) in new[] { (day, CustomFieldKind.Date), (effort, CustomFieldKind.Duration) })
        {
            ProjectDetail grouped = await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, GroupFieldId = field }, Ct);
            Assert.Equal((field, kind), (grouped.GroupField!.Id, grouped.GroupField.Kind));
            long view = await Views.CreateViewAsync(new NewViewForm { Target = target, Name = kind.ToString(), Settings = new SavedViewSettings { GroupBy = TaskGroupBy.Field, GroupFieldId = field } }, Ct);
            Assert.Equal(TaskGrouping.ByField(field), (await Views.GetViewAsync(new ViewReference { Target = target, ViewId = view }, Ct)).View!.Settings.Grouping);
        }

        IProjectTemplateService templates = Cast.Workspace.Server.Api<IProjectTemplateService>(Cast.Mona.Browser);
        long template = await templates.SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, TeamId = Cast.ArtId, Name = "Release" }, Ct);
        ProjectTemplateDetail held = await templates.GetTemplateAsync(template, Ct);
        await templates.ChangeTemplateAsync(ProjectTemplateForm.From(held), Ct);
        held = await templates.GetTemplateAsync(template, Ct);

        Assert.Equal([CustomFieldKind.Date, CustomFieldKind.Duration], held.Fields.Select(field => field.Kind));
        Assert.Equal(held.Fields.Select(field => TaskGrouping.ByField(field.Id!.Value)).ToHashSet(), held.Views.Select(view => view.Settings.Grouping).ToHashSet());
    }

    [Fact]
    public async Task A_rule_sets_clears_and_waits_for_them()
    {
        (long day, long effort) = await AddFieldsAsync();
        await Rules.MakeAsync(("Fill", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = day, FieldDate = DAY },
            new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = effort, FieldSeconds = NINETY_MINUTES });
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Clear",
            Trigger = RuleCast.Gets(WorkStatus.InProgress),
            Conditions = new FilterGroup { Conditions = [On(DAY, FilterOperator.Is), Lasting(FilterOperator.AtLeast, "5400")] },
            Actions = [RuleCast.ClearField(day), RuleCast.ClearField(effort)],
        });

        long task = await AddAsync("Sketch");
        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(task));
        long other = await AddAsync("Paint");
        await SetAsync(new SetFieldValueForm { TaskId = other, FieldId = effort, Seconds = 60 });

        await Rules.StartAsync(task);
        await Rules.StartAsync(other);

        Assert.Equal([null, null], await ValuesAsync(task));
        Assert.Equal(["2027-01-15", "1m"], await ValuesAsync(other));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue,
            () => Rules.MakeAsync(("Wrong", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = day, FieldSeconds = 60 }));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule,
            () => Rules.MakeAsync(("Wrong", RuleCast.Added), new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = effort, FieldSeconds = 61 }));
    }

    [Fact]
    public async Task A_form_asks_for_them_fills_them_and_names_the_task_after_them()
    {
        await AddFieldsAsync();
        IReadOnlyList<CustomFieldSummary> fields = await Cast.Mona.Fields.GetProjectFieldsAsync(Cast.ProjectId, Ct);
        FormCast forms = new(Cast);
        long form = await forms.OpenAsync(content => content.Questions.AddRange([.. fields.Select(FormQuestionForm.For), FormCast.Question(FormQuestionKind.Duration, "How long did it take?")]));

        FormSubmission answers = await forms.AnswerAsync((Cast.Omar, form, "A banner"), filling =>
        {
            filling.Answers[^3].Date = DAY;
            filling.Answers[^2].Seconds = NINETY_MINUTES;
            filling.Answers[^1].Seconds = 61;
        });
        await Assert.ThrowsAsync<AnswersRefusedException>(() => forms.Of(Cast.Omar).SendAsync(answers, Ct));
        answers.Answers[^1].Seconds = 88200;
        long task = (await forms.Of(Cast.Omar).SendAsync(answers, Ct)).TaskId;

        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(task));
        Assert.Equal("**How long did it take?**\n\n24h 30m", (await ReadAsync(task)).Description);
    }

    [Fact]
    public async Task A_duration_answering_an_Arabic_question_is_written_in_Arabic_units_in_the_description_and_the_name()
    {
        const string question = "كم يستغرق العمل؟";
        FormCast forms = new(Cast);
        long form = await forms.OpenAsync(content =>
        {
            content.Questions.Add(FormCast.RequiredQuestion(FormQuestionKind.Duration, question));
            content.NameByPattern();
            content.NameParts = [new FormNamePartForm(FormNamePartKind.Answer, content.Questions[^1].Key)];
        });
        FormFilling filling = new(await forms.ReadAsync(Cast.Omar, form), DAY);
        filling.Answers[0].Line = "A banner";
        filling.Answers[^1].Seconds = NINETY_MINUTES;

        TaskDetail made = await ReadAsync((await forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct)).TaskId);

        Assert.Contains($"**{question}**\n\n1 س 30 د", made.Description, StringComparison.Ordinal);
        Assert.Equal("1 س 30 د", made.Name);
    }

    [Fact]
    public async Task A_task_template_gives_them_and_a_task_saved_as_one_keeps_them()
    {
        (long day, long effort) = await AddFieldsAsync();
        long template = await Templates.CreateAsync("Launch");
        await Templates.SaveAsync((Cast.Mona, template),
            tasks => tasks[0].Fields = [new TemplateFieldForm { FieldId = day, Date = DAY }, new TemplateFieldForm { FieldId = effort, Seconds = NINETY_MINUTES }]);

        long made = await Templates.UseAsync(Cast.Mona, template);

        Assert.Equal(["2027-01-15", "1h 30m"], (await Templates.Of(Cast.Mona).GetTemplateAsync(template, Ct)).Tasks[0].Fields.Select(field => field.ReadPlain()));
        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(made));
    }

    [Fact]
    public async Task They_are_set_on_a_selection_and_skipped_where_a_task_has_the_value()
    {
        (long day, long effort) = await AddFieldsAsync();
        long first = await AddAsync("Sketch");
        long second = await AddAsync("Paint");
        await FillAsync(first, (day, effort));
        ISelectionService selections = Cast.Workspace.Server.Api<ISelectionService>(Cast.Mona.Browser);

        await selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [first, second], FieldId = day, Date = DAY }, Ct);
        await selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [first, second], FieldId = effort, Seconds = NINETY_MINUTES }, Ct);

        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(second));
        IReadOnlyList<ActivityView> history = await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Mona.Browser).GetActivityAsync(first, Ct);
        Assert.Equal(2, history.Count(entry => entry.Kind == ActivityKind.FieldSet));

        await selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [first, second], FieldId = effort }, Ct);
        Assert.Equal([["2027-01-15", null], ["2027-01-15", null]], new[] { await ValuesAsync(first), await ValuesAsync(second) });
    }

    [Fact]
    public async Task The_next_copy_of_a_repeating_task_keeps_them()
    {
        (long day, long effort) = await AddFieldsAsync();
        long task = await AddAsync("Sketch");
        await Cast.Mona.AssignAsync(task, Cast.Mona.Id);
        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, DAY), Ct);
        await Cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.WorkingDays }, Ct);
        await FillAsync(task, (day, effort));

        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        await Rules.RunAsync();

        ProjectDetail project = await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, Filter = TaskFilter.All }, Ct);
        long next = project.Sections.SelectMany(section => section.Tasks).Single(row => row.Name == "Sketch" && row.Id != task).Id;
        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(next));
    }

    [Fact]
    public async Task An_agent_writes_a_date_and_a_duration_in_hours_and_minutes_and_reads_them_the_same_way()
    {
        (long day, long effort) = await AddFieldsAsync();
        long first = await AddAsync("Sketch");
        long second = await AddAsync("Paint");
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser)).AccessToken);

        object[] fields = [new { fieldId = day, date = "2027-01-15" }, new { fieldId = effort, duration = "1.5h" }];
        await agent.CallOkAsync("update_task", new { update = new { taskId = first, fields } });
        await agent.CallOkAsync("update_task", new { update = new { taskIds = new[] { first, second }, fields } });

        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = first });
        Assert.Equal([(CustomFieldKind.Date, "2027-01-15"), (CustomFieldKind.Duration, "1h 30m")], read.Fields.Select(field => (field.Kind, field.Value!)));
        Assert.Equal(["2027-01-15", "1h 30m"], await ValuesAsync(second));
        await agent.AssertRefusedAsync(Refusal.InvalidFieldValue, ("update_task", McpClientCalls.Args(new { update = new { taskId = first, fields = new object[] { new { fieldId = effort, duration = "2 days" } } } })));

        await agent.CallOkAsync("update_task", new { update = new { taskId = first, fields = new object[] { new { fieldId = effort } } } });
        Assert.Equal(["2027-01-15", null], await ValuesAsync(first));
    }

    [Fact]
    public async Task An_agent_answers_a_form_with_a_duration()
    {
        FormCast forms = new(Cast);
        long id = await forms.OpenAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.Duration, "How long?")));
        OpenFormView form = await forms.ReadAsync(Cast.Omar, id);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Omar.Browser)).AccessToken);

        SentForm sent = await agent.ReadAsync<SentForm>("send_form", new { form = Sending("1h 30m") });

        Assert.Equal("**How long?**\n\n1h 30m", (await ReadAsync(sent.TaskId)).Description);
        CallToolResult refused = await agent.CallToolAsync("send_form", McpClientCalls.Args(new { form = Sending("90") }), cancellationToken: Ct);
        Assert.True(refused.IsError);
        Assert.Contains($"{form.Questions[^1].Id}: {nameof(Refusal.UnreadableAnswer)}", McpClientCalls.CodesOf(refused), StringComparison.Ordinal);

        object Sending(string duration) => new
        {
            key = form.Key,
            version = form.Version,
            answers = new object[] { new { questionId = form.Questions[0].Id, text = "A banner" }, new { questionId = form.Questions[^1].Id, duration } },
        };
    }

    private static FilterCondition On(DateOnly? day, FilterOperator filterOperator) =>
        new() { Field = FilterField.CustomField, CustomName = "ship by", CustomKind = CustomFieldKind.Date, Operator = filterOperator, Date = day is null ? null : new FilterDate { Kind = RelativeDay.On, On = day } };

    private static FilterCondition Lasting(FilterOperator filterOperator, params string[] seconds) =>
        new() { Field = FilterField.CustomField, CustomName = "effort", CustomKind = CustomFieldKind.Duration, Operator = filterOperator, Values = [.. seconds] };

    /// <summary>Has Mona add the Date field "Ship by" and the Duration field "Effort" to the project.</summary>
    private async Task<(long Day, long Effort)> AddFieldsAsync() =>
        (await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Ship by", Kind = CustomFieldKind.Date }, Ct),
            await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Effort", Kind = CustomFieldKind.Duration }, Ct));

    /// <summary>Gives the task the 15th and an hour and a half.</summary>
    private async Task FillAsync(long taskId, (long Day, long Effort) fields)
    {
        await SetAsync(new SetFieldValueForm { TaskId = taskId, FieldId = fields.Day, Date = DAY });
        await SetAsync(new SetFieldValueForm { TaskId = taskId, FieldId = fields.Effort, Seconds = NINETY_MINUTES });
    }

    private Task SetAsync(SetFieldValueForm form) => Cast.Mona.Fields.SetFieldValueAsync(form, Ct);

    private Task<TaskDetail> ReadAsync(long taskId) => Cast.Mona.Tasks.GetTaskAsync(taskId, Ct);

    private async Task<List<string?>> ValuesAsync(long taskId) => (await ReadAsync(taskId)).Fields.Select(field => field.ReadPlain()).ToList();

    private async Task<TaskRow> RowAsync(ProjectQuery query, long taskId) =>
        (await Cast.Mona.Projects.GetProjectAsync(query, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == taskId);

    private async Task<List<long>> FindAsync(FilterCondition condition) =>
        (await Cast.Workspace.Server.Api<ISearchService>(Cast.Mona.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToList();

    private async Task AssertFoundAsync(FilterCondition condition, params long[] expected) => Assert.Equal(expected.Order(), await FindAsync(condition));
}
