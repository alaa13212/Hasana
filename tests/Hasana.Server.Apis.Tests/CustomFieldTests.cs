using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class CustomFieldTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_member_creates_Text_Number_and_Dropdown_fields_and_every_task_offers_them_unset()
    {
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = " Notes ", Kind = CustomFieldKind.Text }, Ct);
        long points = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Story points", Kind = CustomFieldKind.Number }, Ct);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", " Large "] }, Ct);

        IReadOnlyList<CustomFieldSummary> fields = await _mona.Fields.GetCustomFieldsAsync(Ct);

        Assert.Equal([(notes, "Notes", CustomFieldKind.Text), (points, "Story points", CustomFieldKind.Number), (size, "Size", CustomFieldKind.Dropdown)],
            fields.Select(field => (field.Id, field.Name, field.Kind)));
        Assert.Equal(["Small", "Large"], fields.Single(field => field.Id == size).Options.Select(option => option.Name));
        TaskDetail task = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal([notes, points, size], task.Fields.Select(field => field.FieldId));
        Assert.All(task.Fields, field => Assert.Equal((null, null, null), (field.Text, field.Number, field.OptionId)));
    }

    [Fact]
    public async Task A_task_takes_a_value_for_each_kind_of_field_and_clears_it_with_an_empty_one()
    {
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long points = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Story points", Kind = CustomFieldKind.Number }, Ct);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        long large = (await _mona.Fields.GetCustomFieldsAsync(Ct)).Single(field => field.Id == size).Options[1].Id;

        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Needs a villain too" }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = points, Number = 3.5m }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = large }, Ct);

        TaskFieldView[] set = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Fields.ToArray();
        Assert.Equal(("Needs a villain too", 3.5m, large), (set[0].Text, set[1].Number, set[2].OptionId));

        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "  " }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = points }, Ct);

        TaskFieldView[] cleared = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Fields.ToArray();
        Assert.Equal((null, null, large), (cleared[0].Text, cleared[1].Number, cleared[2].OptionId));
    }

    [Fact]
    public async Task Creating_a_field_is_refused_for_a_blank_or_taken_name_and_for_options_that_do_not_fit_the_kind()
    {
        await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Size", Kind = CustomFieldKind.Text }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingFieldName, () => CreateAsync(new NewCustomFieldForm { Name = " " }));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateFieldName, () => CreateAsync(new NewCustomFieldForm { Name = " size " }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldOptions, () => CreateAsync(new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldOptions, () => CreateAsync(new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown, OptionNames = ["Low", "low"] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldOptions, () => CreateAsync(new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Dropdown, OptionNames = [""] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldOptions, () => CreateAsync(new NewCustomFieldForm { Name = "Level", Kind = CustomFieldKind.Number, OptionNames = ["Low"] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownFieldKind, () => CreateAsync(new NewCustomFieldForm { Name = "Level", Kind = (CustomFieldKind)99 }));
    }

    [Fact]
    public async Task Setting_a_value_is_refused_for_an_unknown_field_a_value_of_the_wrong_kind_and_someone_who_cannot_change_the_task()
    {
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long points = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Story points", Kind = CustomFieldKind.Number }, Ct);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small"] }, Ct);
        long other = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Other size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Huge"] }, Ct);
        long huge = (await _mona.Fields.GetCustomFieldsAsync(Ct)).Single(field => field.Id == other).Options[0].Id;
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField, () => SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size + 100, Text = "x" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue, () => SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = points, Text = "three" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue, () => SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Number = 3 }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue, () => SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = huge }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFieldValue, () => SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = new string('x', CustomField.MAX_TEXT_LENGTH + 1) }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => SetAsync(new SetFieldValueForm { TaskId = _task + 100, FieldId = notes, Text = "x" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "x" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Mine" }, Ct));
    }

    [Fact]
    public async Task Everyone_who_reads_a_task_sees_its_field_values()
    {
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Needs a villain too" }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        TaskFieldView seen = Assert.Single((await omar.Tasks.GetTaskAsync(_task, Ct)).Fields);

        Assert.Equal(("Notes", "Needs a villain too"), (seen.Name, seen.Text));
    }

    private Task<long> CreateAsync(NewCustomFieldForm form) => _mona.Fields.CreateCustomFieldAsync(form, Ct);

    private Task SetAsync(SetFieldValueForm form) => _mona.Fields.SetFieldValueAsync(form, Ct);
}
