using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class CustomFieldTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _spring;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_spring, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_field_belongs_to_the_project_it_was_created_in_and_only_that_project_s_tasks_offer_it()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long elsewhere = await _mona.QuickAddAsync(ideas, "Name the villain");
        long notes = await CreateAsync((_spring, " Notes "), CustomFieldKind.Text);
        long points = await CreateAsync((_spring, "Story points"), CustomFieldKind.Number);
        long size = await CreateDropdownAsync((_spring, "Size"), "Small", " Large ");

        IReadOnlyList<CustomFieldSummary> fields = await FieldsOf(_spring);

        Assert.Equal([(notes, "Notes", CustomFieldKind.Text), (points, "Story points", CustomFieldKind.Number), (size, "Size", CustomFieldKind.Dropdown)],
            fields.Select(field => (field.Id, field.Name, field.Kind)));
        Assert.Equal(["Small", "Large"], fields.Single(field => field.Id == size).Options.Select(option => option.Name));
        Assert.Empty(await FieldsOf(ideas));
        TaskDetail task = await ReadAsync(_task);
        Assert.Equal([notes, points, size], task.Fields.Select(field => field.FieldId));
        Assert.All(task.Fields, field => Assert.Equal((null, null, null, null), (field.Text, field.Number, field.OptionId, field.ProjectName)));
        Assert.Empty((await ReadAsync(elsewhere)).Fields);
    }

    [Fact]
    public async Task A_task_takes_a_value_for_each_kind_of_field_and_clears_it_with_an_empty_one()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        long points = await CreateAsync((_spring, "Story points"), CustomFieldKind.Number);
        long size = await CreateDropdownAsync((_spring, "Size"), "Small", "Large");
        long large = (await FieldsOf(_spring)).Single(field => field.Id == size).Options[1].Id;

        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Needs a villain too" });
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = points, Number = 3.5m });
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = large });

        TaskFieldView[] set = (await ReadAsync(_task)).Fields.ToArray();
        Assert.Equal(("Needs a villain too", 3.5m, large), (set[0].Text, set[1].Number, set[2].OptionId));

        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "  " });
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = points });

        TaskFieldView[] cleared = (await ReadAsync(_task)).Fields.ToArray();
        Assert.Equal((null, null, large), (cleared[0].Text, cleared[1].Number, cleared[2].OptionId));
    }

    [Fact]
    public async Task Creating_a_field_is_refused_for_a_blank_or_taken_name_and_for_options_that_do_not_fit_the_kind()
    {
        await CreateAsync((_spring, "Size"), CustomFieldKind.Text);

        await AssertRefusedAsync(Refusal.MissingFieldName, new NewCustomFieldForm { Name = " " });
        await AssertRefusedAsync(Refusal.DuplicateFieldName, new NewCustomFieldForm { Name = " size " });
        await AssertRefusedAsync(Refusal.MissingFieldOptions, new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown });
        await AssertRefusedAsync(Refusal.DuplicateFieldOption, new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown, OptionNames = ["Low", "low"] });
        await AssertRefusedAsync(Refusal.MissingFieldOptionName, new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown, OptionNames = [""] });
        await AssertRefusedAsync(Refusal.FieldOptionsOutsideDropdown, new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Number, OptionNames = ["Low"] });
        await AssertRefusedAsync(Refusal.UnknownFieldKind, new NewCustomFieldForm { Name = "Level", Kind = (CustomFieldKind)99 });
    }

    [Fact]
    public async Task Two_projects_may_each_have_a_field_of_the_same_name()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);

        long first = await CreateAsync((_spring, "Size"), CustomFieldKind.Text);
        long second = await CreateAsync((ideas, "size"), CustomFieldKind.Number);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Two_requests_at_once_for_one_name_make_one_field_and_refuse_the_other()
    {
        for (int round = 0; round < 10; round++)
        {
            string name = $"Size {round}";
            Task<long>[] requests = [CreateAsync((_spring, name), CustomFieldKind.Text), CreateAsync((_spring, name.ToUpperInvariant()), CustomFieldKind.Text)];

            await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateFieldName, () => Task.WhenAll(requests));

            Assert.Equal(1, requests.Count(request => request.IsCompletedSuccessfully));
        }

        Assert.Equal(10, (await FieldsOf(_spring)).Count);
    }

    [Fact]
    public async Task A_project_has_a_hundred_fields_at_most_those_off_its_list_counted_and_two_people_adding_the_last_add_one()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long risk = await CreateAsync((ideas, "Risk"), CustomFieldKind.Text);
        await FillAsync(_spring, 98);
        long off = await CreateAsync((_spring, "Retired"), CustomFieldKind.Text);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = off }, Ct);

        List<Refusal?> outcomes = new();
        await _workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {_spring} FOR UPDATE", AddAsync("One"), AddAsync("Other"));

        Assert.Equal([null, Refusal.TooManyCustomFields], outcomes.Order());
        Assert.Equal(100, (await FieldsOf(_spring)).Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCustomFields, () => _mona.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = _spring, FieldId = risk }, Ct));

        Func<Task> AddAsync(string name) => async () =>
        {
            Refusal? outcome = await TestWorkspace.OutcomeAsync(() => CreateAsync((_spring, name), CustomFieldKind.Text));
            lock (outcomes)
                outcomes.Add(outcome);
        };
    }

    [Fact]
    public async Task A_project_with_more_fields_than_one_may_have_keeps_them_and_changes_them_but_gets_no_more()
    {
        await FillAsync(_spring, 101);
        CustomFieldSummary first = (await FieldsOf(_spring))[0];

        await _mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = first.Id, Name = "Renamed" }, Ct);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = first.Id }, Ct);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = first.Id, IsListed = true }, Ct);

        Assert.Equal((101, "Renamed"), ((await FieldsOf(_spring)).Count, (await FieldsOf(_spring))[^1].Name));
        await AssertRefusedAsync(Refusal.TooManyCustomFields, new NewCustomFieldForm { Name = "One more" });
    }

    [Fact]
    public async Task A_Dropdown_gets_five_hundred_options_at_most_by_hand_and_a_copy_keeps_all_its_source_has()
    {
        await AssertRefusedAsync(Refusal.TooManyFieldOptions, new NewCustomFieldForm { Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = Names(501) });
        long size = await CreateDropdownAsync((_spring, "Size"), Names(500));
        EditCustomFieldForm form = new() { FieldId = size, Name = "Size", Options = await AnswersAsync() };
        await RefusedEditAsync(Refusal.TooManyFieldOptions, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [.. form.Options, new FieldOptionAnswer(null, "One more")] });

        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.Add(new CustomFieldOption { CustomFieldId = size, Name = "Imported", Position = 501 });
            await db.SaveChangesAsync(Ct);
        }

        form.Options = (await AnswersAsync()).Reverse().ToList();
        await _mona.Fields.EditCustomFieldAsync(form, Ct);
        Assert.Equal((501, "Imported"), ((await AnswersAsync()).Count, (await AnswersAsync())[0].Name));
        await RefusedEditAsync(Refusal.TooManyFieldOptions, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [.. await AnswersAsync(), new FieldOptionAnswer(null, "One more")] });
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = ideas, FieldId = size }, Ct);
        Assert.Equal((await AnswersAsync()).Select(option => option.Name), Assert.Single(await FieldsOf(ideas)).Options.Select(option => option.Name));

        static string[] Names(int count) => Enumerable.Range(1, count).Select(number => $"Option {number}").ToArray();

        async Task<IReadOnlyList<FieldOptionAnswer>> AnswersAsync() =>
            (await FieldsOf(_spring)).Single(field => field.Id == size).Options.Select(option => new FieldOptionAnswer(option.Id, option.Name)).ToList();
    }

    [Fact]
    public async Task Only_whoever_may_change_the_project_manages_its_fields()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _spring, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = notes, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Fields.MoveCustomFieldAsync(new MoveCustomFieldForm { FieldId = notes, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Fields.GetCloneableFieldsAsync(_spring, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = _spring, FieldId = notes }, Ct));
    }

    [Fact]
    public async Task A_field_of_a_project_the_caller_cannot_read_is_answered_as_unknown()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        long budget = await CreateAsync((secret, "Budget"), CustomFieldKind.Number);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => omar.Fields.GetProjectFieldsAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => omar.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Budget" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField, () => omar.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = budget, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField, () => omar.Fields.MoveCustomFieldAsync(new MoveCustomFieldForm { FieldId = budget, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField, () => omar.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = budget }, Ct));
    }

    [Fact]
    public async Task Fields_are_reordered_taken_off_the_list_and_put_back_at_its_end()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        long points = await CreateAsync((_spring, "Story points"), CustomFieldKind.Number);
        long size = await CreateAsync((_spring, "Size"), CustomFieldKind.Text);

        await _mona.Fields.MoveCustomFieldAsync(new MoveCustomFieldForm { FieldId = size, Places = -2 }, Ct);

        Assert.Equal([size, notes, points], (await ReadAsync(_task)).Fields.Select(field => field.FieldId));

        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes }, Ct);

        Assert.Equal([(size, true), (points, true), (notes, false)], (await FieldsOf(_spring)).Select(field => (field.Id, field.IsListed)));
        Assert.Equal([size, points], (await ReadAsync(_task)).Fields.Select(field => field.FieldId));

        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes, IsListed = true }, Ct);

        Assert.Equal([size, points, notes], (await ReadAsync(_task)).Fields.Select(field => field.FieldId));
    }

    [Fact]
    public async Task A_field_and_its_options_are_renamed_added_to_and_reordered_while_tasks_keep_their_option()
    {
        long size = await CreateDropdownAsync((_spring, "Size"), "Small", "Large");
        CustomFieldOptionSummary[] before = (await FieldsOf(_spring))[0].Options.ToArray();
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = before[1].Id });

        await _mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm
        {
            FieldId = size,
            Name = " T-shirt size ",
            Options = [new(before[1].Id, "Big"), new(null, "Huge"), new(before[0].Id, "Small")],
        }, Ct);

        TaskFieldView field = Assert.Single((await ReadAsync(_task)).Fields);
        Assert.Equal(("T-shirt size", CustomFieldKind.Dropdown), (field.Name, field.Kind));
        Assert.Equal(["Big", "Huge", "Small"], field.Options.Select(option => option.Name));
        Assert.Equal(before[1].Id, field.OptionId);
    }

    [Fact]
    public async Task Editing_a_field_is_refused_for_a_taken_name_removed_or_foreign_options_and_options_that_do_not_fit()
    {
        await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        long size = await CreateDropdownAsync((_spring, "Size"), "Small", "Large");
        long other = await CreateDropdownAsync((_spring, "Level"), "Low");
        CustomFieldOptionSummary[] own = (await FieldsOf(_spring)).Single(field => field.Id == size).Options.ToArray();
        long foreign = (await FieldsOf(_spring)).Single(field => field.Id == other).Options[0].Id;
        FieldOptionAnswer small = new(own[0].Id, "Small");
        FieldOptionAnswer large = new(own[1].Id, "Large");

        await RefusedEditAsync(Refusal.MissingFieldName, new EditCustomFieldForm { FieldId = size, Name = " ", Options = [small, large] });
        await RefusedEditAsync(Refusal.DuplicateFieldName, new EditCustomFieldForm { FieldId = size, Name = "notes", Options = [small, large] });
        await RefusedEditAsync(Refusal.FieldOptionRemoved, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [small] });
        await RefusedEditAsync(Refusal.FieldOptionRemoved, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [small, large, new(foreign, "Low")] });
        await RefusedEditAsync(Refusal.DuplicateFieldOption, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [small, large, new(null, "small")] });
        await RefusedEditAsync(Refusal.MissingFieldOptionName, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [small, large, new(null, " ")] });
        await RefusedEditAsync(Refusal.DuplicateFieldOption, new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [small, large, small] });
        await RefusedEditAsync(Refusal.UnknownField, new EditCustomFieldForm { FieldId = TestWorkspace.UNKNOWN_ID, Name = "Size" });
    }

    [Fact]
    public async Task A_field_is_cloned_from_another_readable_project_with_its_options_and_no_values()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long size = await CreateDropdownAsync((_spring, "Size"), "Small", "Large");
        long large = (await FieldsOf(_spring))[0].Options[1].Id;
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = large });
        long hidden = await CreateAsync((_spring, "Retired"), CustomFieldKind.Text);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = hidden }, Ct);

        IReadOnlyList<CloneableField> cloneable = await _mona.Fields.GetCloneableFieldsAsync(ideas, Ct);
        CloneableField offered = Assert.Single(cloneable, field => field.Id == size);
        Assert.DoesNotContain(cloneable, field => field.Id == hidden);
        long clone = await _mona.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = ideas, FieldId = offered.Id }, Ct);

        Assert.Equal((size, "Size", CustomFieldKind.Dropdown, "Spring release"), (offered.Id, offered.Name, offered.Kind, offered.ProjectName));
        CustomFieldSummary copied = Assert.Single(await FieldsOf(ideas));
        Assert.Equal((clone, "Size", CustomFieldKind.Dropdown), (copied.Id, copied.Name, copied.Kind));
        Assert.Equal(["Small", "Large"], copied.Options.Select(option => option.Name));
        Assert.DoesNotContain(large, copied.Options.Select(option => option.Id));

        await _mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm
        {
            FieldId = clone,
            Name = "Effort",
            Options = copied.Options.Select(option => new FieldOptionAnswer(option.Id, option.Name)).ToList(),
        }, Ct);

        Assert.Equal("Size", (await FieldsOf(_spring))[0].Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField,
            () => _mona.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = ideas, FieldId = hidden }, Ct));
    }

    [Fact]
    public async Task Fields_of_projects_the_caller_cannot_read_are_neither_offered_nor_cloned()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Member));
        long tools = await lina.CreateProjectAsync("Tools", engineering);
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        long budget = await CreateAsync((secret, "Budget"), CustomFieldKind.Number);

        Assert.DoesNotContain(await lina.Fields.GetCloneableFieldsAsync(tools, Ct), field => field.Id == budget);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField,
            () => lina.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = tools, FieldId = budget }, Ct));
    }

    [Fact]
    public async Task Cloning_a_field_whose_name_the_project_already_has_is_refused()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long size = await CreateAsync((_spring, "Size"), CustomFieldKind.Text);
        await CreateAsync((ideas, "SIZE"), CustomFieldKind.Text);

        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateFieldName,
            () => _mona.Fields.CloneCustomFieldAsync(new CloneFieldForm { ProjectId = ideas, FieldId = size }, Ct));
    }

    [Fact]
    public async Task A_task_in_several_projects_offers_the_fields_of_each_it_can_be_read_through_and_names_them()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        long size = await CreateAsync((_spring, "Size"), CustomFieldKind.Text);
        long theme = await CreateAsync((ideas, "Theme"), CustomFieldKind.Text);
        long budget = await CreateAsync((secret, "Budget"), CustomFieldKind.Text);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = secret }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        Assert.Equal([(theme, "Ideas"), (budget, "Secret sequel"), (size, "Spring release")],
            (await ReadAsync(_task)).Fields.Select(field => (field.FieldId, field.ProjectName!)));
        Assert.Equal([(theme, "Ideas"), (size, "Spring release")],
            (await omar.Tasks.GetTaskAsync(_task, Ct)).Fields.Select(field => (field.FieldId, field.ProjectName!)));
    }

    [Fact]
    public async Task A_subtask_at_any_depth_offers_its_top_level_task_s_fields_with_values_of_its_own()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        long theme = await CreateAsync((ideas, "Theme"), CustomFieldKind.Text);
        long size = await CreateAsync((_spring, "Size"), CustomFieldKind.Text);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Head" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Eyes" }, Ct);
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = theme, Text = "Top" });

        await SetAsync(new SetFieldValueForm { TaskId = grandchild, FieldId = theme, Text = "Deep" });

        Assert.Equal([(theme, "Deep"), (size, null)], (await ReadAsync(grandchild)).Fields.Select(field => (field.FieldId, field.Text)));
        Assert.Equal([theme, size], (await ReadAsync(child)).Fields.Select(field => field.FieldId));
        Assert.Equal("Top", (await ReadAsync(_task)).Fields[0].Text);
    }

    [Fact]
    public async Task A_value_is_kept_while_its_field_is_off_the_list_and_cannot_be_changed_then()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Keep me" });
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes }, Ct);

        await RefusedValueAsync(Refusal.FieldNotOnTask, new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Overwritten" });
        await RefusedValueAsync(Refusal.FieldNotOnTask, new SetFieldValueForm { TaskId = _task, FieldId = notes });
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes, IsListed = true }, Ct);

        Assert.Equal("Keep me", Assert.Single((await ReadAsync(_task)).Fields).Text);
    }

    [Fact]
    public async Task A_value_is_kept_while_the_task_is_out_of_the_field_s_project_and_cannot_be_changed_then()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long theme = await CreateAsync((ideas, "Theme"), CustomFieldKind.Text);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = theme, Text = "Keep me" });
        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = ideas }, Ct);

        Assert.Empty((await ReadAsync(_task)).Fields);
        await RefusedValueAsync(Refusal.FieldNotOnTask, new SetFieldValueForm { TaskId = _task, FieldId = theme, Text = "Overwritten" });
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);

        Assert.Equal("Keep me", Assert.Single((await ReadAsync(_task)).Fields).Text);
    }

    [Fact]
    public async Task Setting_a_value_is_refused_for_an_unknown_field_a_value_of_the_wrong_kind_and_someone_who_cannot_change_the_task()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        long points = await CreateAsync((_spring, "Story points"), CustomFieldKind.Number);
        long size = await CreateDropdownAsync((_spring, "Size"), "Small");
        long other = await CreateDropdownAsync((_spring, "Other size"), "Huge");
        long huge = (await FieldsOf(_spring)).Single(field => field.Id == other).Options[0].Id;
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await RefusedValueAsync(Refusal.UnknownField, new SetFieldValueForm { TaskId = _task, FieldId = TestWorkspace.UNKNOWN_ID, Text = "x" });
        await RefusedValueAsync(Refusal.InvalidFieldValue, new SetFieldValueForm { TaskId = _task, FieldId = points, Text = "three" });
        await RefusedValueAsync(Refusal.InvalidFieldValue, new SetFieldValueForm { TaskId = _task, FieldId = notes, Number = 3 });
        await RefusedValueAsync(Refusal.InvalidFieldValue, new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = huge });
        await RefusedValueAsync(Refusal.InvalidFieldValue, new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = new string('x', CustomField.MAX_TEXT_LENGTH + 1) });
        await RefusedValueAsync(Refusal.UnknownTask, new SetFieldValueForm { TaskId = TestWorkspace.UNKNOWN_ID, FieldId = notes, Text = "x" });
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "x" }, Ct));
    }

    [Fact]
    public async Task An_assignee_who_cannot_change_the_project_sets_values()
    {
        long notes = await CreateAsync((_spring, "Notes"), CustomFieldKind.Text);
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (engineering, TeamRole.Lead));
        await _mona.AssignTeamAsync(_task, engineering);
        await omar.AcceptAsync(_task, omar.Id);

        await omar.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Mine" }, Ct);

        Assert.Equal("Mine", Assert.Single((await ReadAsync(_task)).Fields).Text);
    }

    [Fact]
    public async Task An_assignee_who_reads_none_of_the_task_s_projects_learns_nothing_of_its_fields()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Storyboard");
        long size = await CreateDropdownAsync((secret, "Codename"), "Falcon");
        long falcon = (await FieldsOf(secret))[0].Options[0].Id;
        await SetAsync(new SetFieldValueForm { TaskId = hidden, FieldId = size, OptionId = falcon });
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (engineering, TeamRole.Lead));
        await _mona.AssignTeamAsync(hidden, engineering);
        await omar.AcceptAsync(hidden, omar.Id);

        TaskDetail seen = await omar.Tasks.GetTaskAsync(hidden, Ct);

        Assert.Empty(seen.Fields);
        Assert.DoesNotContain(await ActivityOf(omar).GetActivityAsync(hidden, Ct), entry => entry.Kind is ActivityKind.FieldSet or ActivityKind.FieldCleared);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField,
            () => omar.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = hidden, FieldId = size, OptionId = falcon }, Ct));
        Assert.Contains(await ActivityOf(_mona).GetActivityAsync(hidden, Ct), entry => entry is { Kind: ActivityKind.FieldSet, From: "Codename", To: "Falcon" });
    }

    /// <summary>Gives a project <paramref name="count" /> fields as the import from Asana does, past any limit.</summary>
    private async Task FillAsync(long projectId, int count)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        db.CustomFields.AddRange(Enumerable.Range(1, count).Select(number => new CustomField { ProjectId = projectId, Name = $"Field {number}", Position = number }));
        await db.SaveChangesAsync(Ct);
    }

    private ITaskActivityService ActivityOf(TestWorkspace.Member member) => _workspace.Server.Api<ITaskActivityService>(member.Browser);

    private Task<long> CreateAsync((long ProjectId, string Name) field, CustomFieldKind kind) =>
        _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = kind }, Ct);

    private Task<long> CreateDropdownAsync((long ProjectId, string Name) field, params string[] options) =>
        _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = CustomFieldKind.Dropdown, OptionNames = options }, Ct);

    private Task<IReadOnlyList<CustomFieldSummary>> FieldsOf(long projectId) => _mona.Fields.GetProjectFieldsAsync(projectId, Ct);

    private Task<TaskDetail> ReadAsync(long taskId) => _mona.Tasks.GetTaskAsync(taskId, Ct);

    private Task SetAsync(SetFieldValueForm form) => _mona.Fields.SetFieldValueAsync(form, Ct);

    private Task AssertRefusedAsync(Refusal refusal, NewCustomFieldForm form)
    {
        form.ProjectId = _spring;
        return TestWorkspace.AssertRefusedAsync(refusal, () => _mona.Fields.CreateCustomFieldAsync(form, Ct));
    }

    private Task RefusedEditAsync(Refusal refusal, EditCustomFieldForm form) =>
        TestWorkspace.AssertRefusedAsync(refusal, () => _mona.Fields.EditCustomFieldAsync(form, Ct));

    private Task RefusedValueAsync(Refusal refusal, SetFieldValueForm form) =>
        TestWorkspace.AssertRefusedAsync(refusal, () => SetAsync(form));
}
