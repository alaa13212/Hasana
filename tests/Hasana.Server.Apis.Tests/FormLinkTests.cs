using System.Globalization;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Server.Apis.Tests;

/// <summary>Answers linked to the description, Custom fields and Tags, and tasks named by a pattern.</summary>
public sealed class FormLinkTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const int RACES = 5;

    /// <summary>The fields <see cref="AddFieldsAsync" /> added last.</summary>
    private IReadOnlyList<CustomFieldSummary> _fields = [];

    [Fact]
    public async Task Linked_answers_fill_the_description_and_fields_alone_and_the_others_follow_under_their_questions()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(LinkEverything);

        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), AnswerEverything);

        TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal([("Brand", "Acme"), ("Width", "3.5"), ("Channel", "App"), ("Arabic", "Needed")], Values(detail));
        Assert.Equal("For **families**.\n\n**Anything else?**\n\nNo", detail.Description);
        Assert.Equal((null, null, null), (detail.DueDate, detail.StartDate, detail.SuggestedAssignee));
    }

    [Fact]
    public async Task In_a_private_project_answers_to_fields_are_written_into_the_description_too()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await AddFieldsAsync(hidden);
        long form = await Forms.OpenAsync(LinkEverything, hidden);

        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), AnswerEverything);

        TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal([("Brand", "Acme"), ("Width", "3.5"), ("Channel", "App"), ("Arabic", "Needed")], Values(detail));
        TaskDetail asSender = await Cast.Omar.Tasks.GetTaskAsync(task, Ct);
        Assert.Empty(asSender.Fields);
        Assert.Equal(detail.DescriptionHtml, asSender.DescriptionHtml);
        Assert.Equal(
            """
            For **families**.

            **Anything else?**

            No

            **Which brand?**

            Acme

            **How wide?**

            3\.5

            **Which channel?**

            App

            **Arabic text?**

            Yes
            """.ReplaceLineEndings("\n"), detail.Description);
    }

    [Fact]
    public async Task Of_several_answers_to_one_place_the_first_given_fills_it_and_the_others_are_written_under_their_questions()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(content =>
        {
            foreach (string label in new[] { "One", "Two", "Three" })
                content.Questions.Add(Linked(FormCast.Question(FormQuestionKind.ShortText, $"Brand {label}"), FieldNamed("Brand")));

            foreach (string label in new[] { "One", "Two", "Three" })
            {
                FormQuestionForm text = FormCast.Question(FormQuestionKind.LongText, $"Text {label}");
                text.Fill(FormAnswerPlace.Description);
                content.Questions.Add(text);
            }
        });

        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling =>
        {
            filling.Answers[3].Line = "Second";
            filling.Answers[4].Line = "Third";
            filling.Answers[6].Text = "Two";
            filling.Answers[7].Text = "Three";
        });

        TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Contains(("Brand", "Second"), Values(detail));
        Assert.Equal("Two\n\n**Brand Three**\n\nThird\n\n**Text Three**\n\nThree", detail.Description);
    }

    [Fact]
    public async Task An_option_adds_its_Tag_while_the_project_lists_it()
    {
        foreach (string name in new[] { "Print", "Rush" })
            await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = name }, Ct);

        IReadOnlyList<ProjectTagView> tags = await Cast.Mona.Tags.GetProjectTagsAsync(Cast.ProjectId, Ct);
        long form = await Forms.OpenAsync(content =>
        {
            FormQuestionForm channels = FormCast.Choice((FormQuestionKind.MultipleChoice, "Where?"), "Web", "Poster", "Today");
            channels.Options = [channels.Options[0], channels.Options[1] with { TagId = tags[0].Id }, channels.Options[2] with { TagId = tags[1].Id }];
            content.Questions.Add(channels);
        });

        Assert.Equal(["Print", "Rush"], await SendAsync());
        await Cast.Mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = Cast.ProjectId, TagId = tags[1].Id }, Ct);
        Assert.Equal(["Print"], await SendAsync());

        Assert.Equal([("Print", true), ("Rush", false)], (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Places.Tags.Select(tag => (tag.Name, tag.IsListed)));
        await Forms.ChangeAsync(form, content => content.Name = "Renamed");
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = "rush" }, Ct);
        Assert.Equal(["Print", "Rush"], await SendAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => Forms.ChangeAsync(form, content =>
            content.Questions[^1].Options = content.Questions[^1].Options.Select(option => option with { TagId = TestWorkspace.UNKNOWN_ID }).ToList()));

        async Task<IEnumerable<string>> SendAsync()
        {
            long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[2], 0, 1, 2));
            TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
            Assert.Equal("**Where?**\n\n- Web\n- Poster\n- Today", detail.Description);
            await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
            return db.TaskTags.Where(tag => tag.TaskId == task).Select(tag => tag.Tag.Name).Order().ToList();
        }
    }

    [Fact]
    public async Task A_Tag_taken_off_the_list_before_the_form_is_saved_is_kept_and_adds_nothing_until_it_returns()
    {
        long elsewhere = await Cast.Mona.CreateProjectAsync("Elsewhere", Cast.ArtId);
        long rush = await AddTagAsync(Cast.ProjectId, "Rush");
        long foreign = await AddTagAsync(elsewhere, "Foreign");
        long form = await Forms.OpenAsync();
        await RemoveAsync(Cast.ProjectId, rush);
        await RemoveAsync(elsewhere, foreign);

        await Forms.ChangeAsync(form, content =>
        {
            FormQuestionForm urgent = FormCast.Question(FormQuestionKind.YesNo, "Urgent?");
            urgent.Options = [urgent.Options[0] with { TagId = rush }, urgent.Options[1]];
            content.Questions.Add(urgent);
        });

        FormBuilderView saved = await Forms.Of(Cast.Dina).GetFormAsync(form, Ct);
        Assert.Equal(rush, saved.Questions[^1].Options[0].TagId);
        Assert.Equal(new FormTag(rush, "Rush", IsListed: false), Assert.Single(saved.Places.Tags));
        Assert.Empty(await SendAsync());
        await AddTagAsync(Cast.ProjectId, "rush");
        Assert.Equal([rush], await SendAsync());
        await RemoveAsync(Cast.ProjectId, rush);
        Assert.Empty(await SendAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => Forms.ChangeAsync(form, content =>
            content.Questions[^1].Options = [content.Questions[^1].Options[0], content.Questions[^1].Options[1] with { TagId = foreign }]));

        async Task<long> AddTagAsync(long projectId, string name)
        {
            await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = projectId, Name = name }, Ct);
            return Assert.Single(await Cast.Mona.Tags.GetProjectTagsAsync(projectId, Ct)).Id;
        }

        Task RemoveAsync(long projectId, long tagId) => Cast.Mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = projectId, TagId = tagId }, Ct);

        async Task<List<long>> SendAsync()
        {
            long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[2], 0));
            await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
            return db.TaskTags.Where(tag => tag.TaskId == task).Select(tag => tag.TagId).ToList();
        }
    }

    [Fact]
    public async Task A_question_whose_field_left_the_list_stays_and_writes_into_the_description_until_the_field_returns()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(LinkEverything);
        long channel = (await FieldsAsync(Cast.ProjectId)).Single(field => field.Name == "Channel").Id;
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[6], 1));
        Assert.False(await IsMarkedAsync());

        await SetListedAsync(false);

        Assert.True(await IsMarkedAsync());
        FormBuilderView held = await Forms.Of(Cast.Dina).GetFormAsync(form, Ct);
        FormQuestionView kept = held.Questions[6];
        Assert.Equal(("Which channel?", FormAnswerPlace.CustomField, channel), (kept.Label, kept.Fills, kept.CustomFieldId));
        Assert.Equal(["Web", "App"], kept.Options.Select(option => option.Name));
        TaskDetail without = await SendAsync(sent);
        Assert.Equal(("**Which channel?**\n\nApp", 0), (without.Description, Values(without).Count));
        await Forms.ChangeAsync(form, content => content.AfterSending = "Thanks");

        await SetListedAsync(true);

        Assert.False(await IsMarkedAsync());
        sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[6], 1));
        TaskDetail with = await SendAsync(sent);
        Assert.Equal(("", ("Channel", "App")), (with.Description, Assert.Single(Values(with))));

        Task SetListedAsync(bool isListed) => Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = channel, IsListed = isListed }, Ct);

        async Task<bool> IsMarkedAsync() => Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms).HasMissingField;

        async Task<TaskDetail> SendAsync(FormSubmission answers) => await Cast.Mona.Tasks.GetTaskAsync((await Forms.Of(Cast.Omar).SendAsync(answers, Ct)).TaskId, Ct);
    }

    [Fact]
    public async Task A_field_taken_off_the_list_while_answers_are_on_their_way_loses_none()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(LinkEverything);
        long task = 0;
        long brand = (await FieldsAsync(Cast.ProjectId)).Single(field => field.Name == "Brand").Id;
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => filling.Answers[4].Line = "Acme");

        await Cast.Workspace.WhileHeldAsync($"UPDATE custom_fields SET is_off_list = true WHERE id = {brand} AND (SELECT id FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE) IS NOT NULL",
            async () => task = (await Forms.Of(Cast.Omar).SendAsync(sent, Ct)).TaskId);

        Assert.Equal("**Which brand?**\n\nAcme", (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Description);
    }

    [Fact]
    public async Task A_choice_linked_to_a_Dropdown_follows_the_fields_options_and_keeps_what_depends_on_them()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(content =>
        {
            LinkEverything(content);
            content.Questions.Add(FormCast.ShownFor(FormCast.Question(FormQuestionKind.ShortText, "Which app?"), (content.Questions[6], [1])));
        });
        FormSubmission early = await Forms.AnswerAsync((Cast.Omar, form, "A banner"));
        CustomFieldSummary channel = (await FieldsAsync(Cast.ProjectId)).Single(field => field.Name == "Channel");

        await Cast.Mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm
        {
            FieldId = channel.Id,
            Name = "Channel",
            Options = [new FieldOptionAnswer(null, "Print"), new FieldOptionAnswer(channel.Options[1].Id, "Mobile app"), new FieldOptionAnswer(channel.Options[0].Id, "Web")],
        }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormChanged, () => Forms.Of(Cast.Omar).SendAsync(early, Ct));
        IReadOnlyList<FormQuestionView> questions = (await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct)).Questions;
        Assert.Equal(["Print", "Mobile app", "Web"], questions[6].Options.Select(option => option.Name));
        Assert.Equal([questions[6].Options[1].Id], questions[8].ShownFor);
        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[6], 0));
        Assert.Equal(("Channel", "Print"), Assert.Single(Values(await Cast.Mona.Tasks.GetTaskAsync(task, Ct))));
    }

    [Fact]
    public async Task Linking_a_choice_while_the_fields_options_change_leaves_it_with_the_options_the_field_has()
    {
        await AddFieldsAsync(Cast.ProjectId);
        for (int race = 0; race < RACES; race++)
        {
            CustomFieldSummary channel = (await FieldsAsync(Cast.ProjectId)).Single(field => field.Name == "Channel");
            long form = await Forms.OpenAsync();
            FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(form, Ct));
            content.Questions.Add(Linked(FormCast.Question(FormQuestionKind.SingleChoice, "Which channel?"), channel));
            EditCustomFieldForm edit = new()
            {
                FieldId = channel.Id,
                Name = "Channel",
                Options = [new FieldOptionAnswer(null, $"New {race}"), new FieldOptionAnswer(channel.Options[1].Id, $"Kept {race}"), .. channel.Options.Where((_, place) => place != 1).Select(option => new FieldOptionAnswer(option.Id, option.Name))],
            };

            await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
                () => Forms.Of(Cast.Dina).SaveFormAsync(content, Ct), () => Cast.Mona.Fields.EditCustomFieldAsync(edit, Ct));

            CustomFieldSummary changed = (await FieldsAsync(Cast.ProjectId)).Single(field => field.Id == channel.Id);
            Assert.Equal(edit.Options.Select(option => option.Name), changed.Options.Select(option => option.Name));
            FormQuestionView saved = (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Questions[^1];
            Assert.Equal(changed.Options.Select(option => (option.Name, (long?)option.Id)), saved.Options.Select(option => (option.Name, option.FieldOptionId)));
        }
    }

    [Fact]
    public async Task Saving_a_linked_choice_with_words_of_its_own_takes_the_fields()
    {
        await AddFieldsAsync(Cast.ProjectId);
        long form = await Forms.OpenAsync(LinkEverything);

        await Forms.ChangeAsync(form, content => content.Questions[6].Options = [FormOptionForm.New() with { Name = "Mine" }, content.Questions[6].Options[1] with { Name = "Other" }]);

        Assert.Equal(["Web", "App"], (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Questions[6].Options.Select(option => option.Name));
    }

    [Fact]
    public async Task A_link_the_question_cannot_have_is_refused()
    {
        long elsewhere = await Cast.Mona.CreateProjectAsync("Elsewhere", Cast.ArtId);
        await AddFieldsAsync(elsewhere);
        await AddFieldsAsync(Cast.ProjectId);
        long foreign = (await FieldsAsync(elsewhere))[0].Id;
        long form = await Forms.OpenAsync(LinkEverything);

        await RefusedAsync(Refusal.UnknownField, content => content.Questions[4].CustomFieldId = foreign);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[4].CustomFieldId = content.Questions[5].CustomFieldId);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[4].CustomFieldId = null);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[3].CustomFieldId = content.Questions[4].CustomFieldId);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[3].Fill(FormAnswerPlace.Description));
        await RefusedAsync(Refusal.MissingFieldOption, content => content.Questions[7].Options = [content.Questions[7].Options[0], content.Questions[7].Options[1] with { FieldOptionId = null }]);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[7].Options = content.Questions[7].Options.Select(option => option with { FieldOptionId = content.Questions[6].Options[0].FieldOptionId }).ToList());

        Task RefusedAsync(Refusal expected, Action<FormContentForm> change) => TestWorkspace.AssertRefusedAsync(expected, () => Forms.ChangeAsync(form, change));
    }

    [Fact]
    public async Task A_sender_learns_of_no_field_or_Tag_the_answers_fill()
    {
        await AddFieldsAsync(Cast.ProjectId);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = "Print" }, Ct);
        long tag = (await Cast.Mona.Tags.GetProjectTagsAsync(Cast.ProjectId, Ct))[0].Id;
        long form = await Forms.OpenAsync(content =>
        {
            LinkEverything(content);
            content.Questions[6].Options = content.Questions[6].Options.Select(option => option with { TagId = tag }).ToList();
        });

        OpenFormView open = await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct);

        Assert.All(open.Questions, question => Assert.Null(question.CustomFieldId));
        Assert.All(open.Questions.SelectMany(question => question.Options), option => Assert.Equal((null, null), (option.FieldOptionId, option.TagId)));
    }

    [Fact]
    public async Task A_name_made_of_parts_leaves_out_the_empty_ones_and_falls_back_to_the_forms_name()
    {
        long form = await Forms.OpenAsync(content =>
        {
            FormQuestionForm urgent = FormCast.Question(FormQuestionKind.YesNo, "Urgent?");
            content.Questions.AddRange(
            [
                FormCast.Choice((FormQuestionKind.SingleChoice, "Which size?"), "Small", "Large"), FormCast.Question(FormQuestionKind.Number, "How many?"),
                urgent, FormCast.ShownFor(FormCast.Question(FormQuestionKind.Date, "Which day?"), (urgent, [0])),
            ]);
            content.NameByPattern();
            content.Questions[0].IsRequired = false;
            content.NameParts = content.Questions.Where((_, place) => place != 1).Select(question => new FormNamePartForm(FormNamePartKind.Answer, question.Key)).ToList();
        });

        Assert.Equal("A banner - Large - 1,200 - Yes - 2027-01-20", await NameAsync("A banner", filling =>
        {
            FormCast.Pick(filling.Answers[2], 1);
            filling.Answers[3].Number = 1200;
            FormCast.Pick(filling.Answers[4], 0);
            filling.Answers[5].Date = new DateOnly(2027, 1, 20);
        }));
        Assert.Equal("Small - No", await NameAsync(" ", filling =>
        {
            FormCast.Pick(filling.Answers[2], 0);
            FormCast.Pick(filling.Answers[4], 1);
            filling.Answers[5].Date = new DateOnly(2027, 1, 20);
        }));
        Assert.Equal("Banner request", await NameAsync(" ", _ => { }));

        int version = (await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct)).Version;
        await Forms.ChangeAsync(form, _ => { });
        Assert.Equal(version, (await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct)).Version);
        await Forms.ChangeAsync(form, content =>
        {
            content.Remove(content.Questions[2]);
            content.NameParts = [new FormNamePartForm(FormNamePartKind.FormName), content.NameParts[0], new FormNamePartForm(FormNamePartKind.Sender)];
        });
        Assert.Equal("Banner request - A banner - Omar Haddad", await NameAsync("A banner", _ => { }));

        async Task<string> NameAsync(string first, Action<FormFilling> answer)
        {
            FormFilling filling = new(await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct), DateOnly.MinValue);
            filling.Answers[0].Line = first;
            answer(filling);
            long task = (await Forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct)).TaskId;
            TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
            Assert.Equal(first.Trim().Length > 0, detail.Description.Contains("**What do you need?**"));
            return detail.Name;
        }
    }

    [Fact]
    public async Task A_name_longer_than_a_tasks_is_cut()
    {
        long form = await Forms.OpenAsync(content => content.NameByPattern());
        FormFilling filling = new(await Forms.Of(Cast.Omar).GetOpenFormAsync(form, Ct), DateOnly.MinValue);
        filling.Answers[0].Line = new string('a', QuestionAnswer.MAX_LINE_LENGTH);

        long task = (await Forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct)).TaskId;

        string name = (await Cast.Omar.Tasks.GetTaskAsync(task, Ct)).Name;
        Assert.StartsWith("Banner request - aaa", name);
        Assert.Equal(TaskItem.MAX_NAME_LENGTH, name.Length);
    }

    [Fact]
    public async Task A_name_of_answers_it_cannot_hold_or_with_a_question_that_names_the_task_is_refused_and_can_be_a_question_again()
    {
        long form = await Forms.OpenAsync(content =>
        {
            content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Tell us"));
            content.NameByPattern();
        });

        await RefusedAsync(content => content.NameParts.Add(new FormNamePartForm(FormNamePartKind.Answer, content.Questions[2].Key)));
        await RefusedAsync(content => content.NameParts.Add(content.NameParts[0]));
        await RefusedAsync(content => content.NameParts.Add(new FormNamePartForm(FormNamePartKind.Answer, Guid.NewGuid())));
        await RefusedAsync(content => (content.Questions[0].Fills, content.Questions[0].IsRequired) = (FormAnswerPlace.Name, true));
        await RefusedAsync(content => content.IsNamedByPattern = false);

        await Forms.ChangeAsync(form, content => content.NameByQuestion("What?"));

        FormBuilderView named = await Forms.Of(Cast.Dina).GetFormAsync(form, Ct);
        Assert.Equal((false, 0, FormAnswerPlace.Name, "What do you need?"), (named.IsNamedByPattern, named.NameParts.Count, named.Questions[0].Fills, named.NameQuestion));

        Task RefusedAsync(Action<FormContentForm> change) => TestWorkspace.AssertRefusedAsync(Refusal.InvalidFormQuestions, () => Forms.ChangeAsync(form, change));
    }

    [Fact]
    public async Task Whoever_changes_the_form_is_told_what_the_project_has_to_fill()
    {
        await AddFieldsAsync(Cast.ProjectId);
        TestWorkspace.Member above = await Cast.Workspace.AddPersonToAsync("Rana Aziz", (Cast.StudioId, TeamRole.Dispatcher));
        long form = await Forms.OpenAsync();

        FormTaskPlaces places = (await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Places;

        Assert.Equal((true, false), (places.CanAddFields, places.IsPrivate));
        Assert.Equal(["Brand", "Width", "Channel", "Arabic"], places.ListedFields.Select(field => field.Name));
        bool canAdd = (await Forms.Of(above).GetFormAsync(form, Ct)).Places.CanAddFields;
        Refusal? outcome = await TestWorkspace.OutcomeAsync(() => above.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Theirs" }, Ct));
        Assert.Equal(canAdd ? null : Refusal.ProjectChangeNotAllowed, outcome);
    }

    /// <summary>Questions 2 to 7: one that opens the description, one that fills nothing, and one for each field <see cref="AddFieldsAsync" /> adds.</summary>
    private void LinkEverything(FormContentForm content)
    {
        FormQuestionForm audience = FormCast.Question(FormQuestionKind.LongText, "Who is it for?");
        audience.Fill(FormAnswerPlace.Description);
        FormQuestionForm arabic = Linked(FormCast.Question(FormQuestionKind.YesNo, "Arabic text?"), FieldNamed("Arabic"));
        arabic.Options = arabic.Options.Zip(FieldNamed("Arabic").Options, (option, field) => option with { FieldOptionId = field.Id }).ToList();
        content.Questions.AddRange(
        [
            audience,
            FormCast.Question(FormQuestionKind.ShortText, "Anything else?"),
            Linked(FormCast.Question(FormQuestionKind.ShortText, "Which brand?"), FieldNamed("Brand")),
            Linked(FormCast.Question(FormQuestionKind.Number, "How wide?"), FieldNamed("Width")),
            Linked(FormCast.Question(FormQuestionKind.SingleChoice, "Which channel?"), FieldNamed("Channel")),
            arabic,
        ]);
    }

    private static void AnswerEverything(FormFilling filling)
    {
        filling.Answers[2].Text = "For **families**.";
        filling.Answers[3].Line = "No";
        filling.Answers[4].Line = " Acme ";
        filling.Answers[5].Number = 3.5m;
        FormCast.Pick(filling.Answers[6], 1);
        FormCast.Pick(filling.Answers[7], 0);
    }

    private static FormQuestionForm Linked(FormQuestionForm question, CustomFieldSummary field)
    {
        question.Fill(field);
        return question;
    }

    private static List<(string, string?)> Values(TaskDetail detail) => detail.Fields.Where(field => field.Text is not null || field.Number is not null || field.OptionId is not null)
        .Select(field => (field.Name, field.ReadAs(CultureInfo.InvariantCulture))).ToList();

    private CustomFieldSummary FieldNamed(string name) => _fields.Single(field => field.Name == name);

    private async Task AddFieldsAsync(long projectId)
    {
        NewCustomFieldForm[] wanted =
        [
            new() { Name = "Brand" },
            new() { Name = "Width", Kind = CustomFieldKind.Number },
            new() { Name = "Channel", Kind = CustomFieldKind.Dropdown, OptionNames = ["Web", "App"] },
            new() { Name = "Arabic", Kind = CustomFieldKind.Dropdown, OptionNames = ["Needed", "Not needed"] },
        ];
        foreach (NewCustomFieldForm field in wanted)
        {
            field.ProjectId = projectId;
            await Cast.Mona.Fields.CreateCustomFieldAsync(field, Ct);
        }

        _fields = await FieldsAsync(projectId);
    }

    private Task<IReadOnlyList<CustomFieldSummary>> FieldsAsync(long projectId) => Cast.Mona.Fields.GetProjectFieldsAsync(projectId, Ct);
}
