using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>The conditions of Rules on Custom fields and options that are renamed or removed, and conditions that cannot be read.</summary>
public sealed class RuleFieldConditionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string BLOCKED = "Blocked";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;
    private CustomFieldSummary _stage = null!;

    public async ValueTask InitializeAsync()
    {
        (_cast, _rules) = await RuleCast.StartWithWorkersAsync(postgres);
        await _cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Stage", Kind = CustomFieldKind.Dropdown, OptionNames = [BLOCKED, "Ready"] }, Ct);
        _stage = Assert.Single(await _cast.Mona.Fields.GetProjectFieldsAsync(_cast.ProjectId, Ct));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Theory]
    [InlineData(FilterOperator.Is, WorkStatus.Done, WorkStatus.InProgress)]
    [InlineData(FilterOperator.IsNot, WorkStatus.InProgress, WorkStatus.Done)]
    public async Task A_condition_follows_its_field_and_option_when_they_are_renamed(FilterOperator filterOperator, WorkStatus onBlocked, WorkStatus onReady)
    {
        long rule = await MakeAsync(On(filterOperator, BLOCKED));
        (long blocked, long ready) = (await AddAsync(0), await AddAsync(1));

        await RenameAsync("Phase", "On hold");
        await StartAsync(blocked);
        await StartAsync(ready);

        Assert.Equal((onBlocked, onReady), (await StatusAsync(blocked), await StatusAsync(ready)));
        FilterCondition read = Assert.Single((await ReadAsync(rule)).Conditions!.Conditions);
        Assert.Equal(("Phase", "On hold", false), (read.CustomName, Assert.Single(read.Values), read.IsUnavailable));
        Assert.Equal(1, await CountAsync(read));
    }

    [Theory]
    [InlineData(FilterOperator.Is, false)]
    [InlineData(FilterOperator.IsNot, false)]
    [InlineData(FilterOperator.Is, true)]
    [InlineData(FilterOperator.IsNot, true)]
    public async Task A_condition_whose_field_or_option_was_removed_stops_the_rule_even_once_another_takes_the_name(FilterOperator filterOperator, bool isOption)
    {
        ServerLog log = new(LogLevel.Warning);
        _cast.Workspace.Server.Services.GetRequiredService<ILoggerFactory>().AddProvider(log);
        long rule = await MakeAsync(On(filterOperator, BLOCKED));
        (long blocked, long ready) = (await AddAsync(0), await AddAsync(1));

        await RemoveAsync(isOption);
        await StartAsync(blocked);
        await StartAsync(ready);

        Assert.Equal((WorkStatus.InProgress, WorkStatus.InProgress), (await StatusAsync(blocked), await StatusAsync(ready)));
        Assert.True(log.Has($"Rule {rule} of project {_cast.ProjectId} left task {ready} alone: its trigger or a condition names something that is gone"));
        RuleView read = await ReadAsync(rule);
        FilterCondition gone = Assert.Single(read.Conditions!.Conditions);
        Assert.Equal((true, !isOption), (gone.IsUnavailable, gone.IsFieldGone));
        Assert.Equal(isOption ? [BLOCKED] : null, gone.GoneOptions);
        Assert.Null(await CountAsync(gone));
        await SaveAsync(read, form => form.Name = "Renamed");
        Assert.True(Assert.Single((await ReadAsync(rule)).Conditions!.Conditions).IsUnavailable);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, async () => await SaveAsync(await ReadAsync(rule), form => form.Conditions!.IsAny = true));
    }

    [Fact]
    public async Task A_form_read_before_a_rename_saves_what_it_named_and_a_new_choice_goes_by_its_name_of_now()
    {
        long rule = await MakeAsync(On(FilterOperator.Is, BLOCKED));
        RuleView before = await ReadAsync(rule);
        await RenameAsync("Phase", "On hold");

        await SaveAsync(before, form => form.Name = "Renamed");
        Assert.Equal("On hold", Assert.Single(Assert.Single((await ReadAsync(rule)).Conditions!.Conditions).Values));

        await SaveAsync(await ReadAsync(rule), form => form.Conditions!.Conditions[0].Values = ["Ready"]);
        Assert.Equal(new Dictionary<string, long> { ["Ready"] = _stage.Options[1].Id }, Assert.Single((await ReadAsync(rule)).Conditions!.Conditions).OptionIds);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, async () => await SaveAsync(await ReadAsync(rule), form => form.Conditions!.Conditions[0].Values = [BLOCKED]));
    }

    [Fact]
    public async Task Conditions_that_cannot_be_read_stop_the_rule_and_are_told_as_something_gone()
    {
        ServerLog log = new(LogLevel.Warning);
        _cast.Workspace.Server.Services.GetRequiredService<ILoggerFactory>().AddProvider(log);
        long rule = await MakeAsync(On(FilterOperator.IsNot, BLOCKED));
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.Rules.Where(item => item.Id == rule).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ConditionsText, "{ not a filter"), Ct);

        long ready = await AddAsync(1);
        await StartAsync(ready);

        Assert.Equal(WorkStatus.InProgress, await StatusAsync(ready));
        Assert.True(log.Has($"Rule {rule} of project {_cast.ProjectId} left task {ready} alone"));
        await SaveAsync(await ReadAsync(rule), form => form.Name = "Renamed");
        Assert.True(Assert.Single((await ReadAsync(rule)).Conditions!.Conditions).IsFieldGone);
    }

    private static FilterCondition On(FilterOperator filterOperator, string option) =>
        new() { Field = FilterField.CustomField, CustomName = "stage", CustomKind = CustomFieldKind.Dropdown, Operator = filterOperator, Values = [option] };

    private Task<long> MakeAsync(FilterCondition condition) => _rules.MakeAsync(_cast.Mona, new RuleForm
    {
        Holder = RuleHolder.OfProject(_cast.ProjectId),
        Name = "Close",
        Trigger = RuleCast.Gets(WorkStatus.InProgress),
        Conditions = new FilterGroup { Conditions = [condition] },
        Actions = [RuleCast.Set(WorkStatus.Done)],
    });

    /// <summary>Adds a task that has the option at <paramref name="place" />.</summary>
    private async Task<long> AddAsync(int place)
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Task {place}");
        await _cast.Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = _stage.Id, OptionId = _stage.Options[place].Id }, Ct);
        return task;
    }

    private Task StartAsync(long taskId) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.InProgress }, Ct);

    private async Task<WorkStatus> StatusAsync(long taskId) => (await _rules.OutcomeAsync(taskId)).Status;

    /// <summary>Renames the field to <paramref name="field" /> and its first option to <paramref name="option" />.</summary>
    private Task RenameAsync(string field, string option) =>
        _cast.Mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = _stage.Id, Name = field, Options = [new FieldOptionAnswer(_stage.Options[0].Id, option), new FieldOptionAnswer(_stage.Options[1].Id, "Ready")] }, Ct);

    /// <summary>Removes the first option, or the field, and gives what it was called to a new one.</summary>
    private async Task RemoveAsync(bool isOption)
    {
        if (isOption)
        {
            await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
            await db.TaskFieldValues.Where(value => value.OptionId == _stage.Options[0].Id).ExecuteDeleteAsync(Ct);
            await db.CustomFieldOptions.Where(option => option.Id == _stage.Options[0].Id).ExecuteDeleteAsync(Ct);
            await _cast.Mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = _stage.Id, Name = "Stage", Options = [new FieldOptionAnswer(_stage.Options[1].Id, "Ready"), new FieldOptionAnswer(null, BLOCKED)] }, Ct);
            return;
        }

        await RenameAsync("Old stage", BLOCKED);
        await _cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = _stage.Id }, Ct);
        await _cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Stage", Kind = CustomFieldKind.Dropdown, OptionNames = [BLOCKED] }, Ct);
    }

    private async Task<RuleView> ReadAsync(long ruleId) => (await _rules.Of(_cast.Mona).GetRulesAsync(_cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId);

    private Task<SavedRule> SaveAsync(RuleView rule, Action<RuleForm> change)
    {
        RuleForm form = RuleForm.From(rule, RuleHolder.OfProject(_cast.ProjectId));
        change(form);
        return _rules.Of(_cast.Mona).SaveRuleAsync(form, Ct);
    }

    private async Task<int?> CountAsync(FilterCondition condition)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Tasks.ExecuteUpdateAsync(setters => setters.SetProperty(task => task.ClosedAt, (DateTimeOffset?)null), Ct);
        return (await _rules.Of(_cast.Mona).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfProject(_cast.ProjectId), Conditions = new FilterGroup { Conditions = [condition] } }, Ct)).Count;
    }
}
