using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>How many tasks the Filter menu of a project says each value of a field has.</summary>
public sealed class FilterValueCountTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly IReadOnlyList<RelativeDay> PERIODS = [RelativeDay.Today, RelativeDay.ThisWeek, RelativeDay.LastMonth, RelativeDay.NextDays, RelativeDay.LastDays];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;
    private long _project;
    private long _print;
    private long _form;
    private long _hiddenForm;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _print = await _workspace.CreateTeamAsync("Print");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_print, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        long hidden = await _sara.CreateProjectAsync("Secret", (_print, ItemVisibility.Private));
        await FillAsync(hidden);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    /// <summary>A filter that asks for completed tasks shows them whatever the completion filter says, and one where any condition is enough does not.</summary>
    [Theory]
    [InlineData(TaskFilter.All, false, 0)]
    [InlineData(TaskFilter.Incomplete, false, 0)]
    [InlineData(TaskFilter.Incomplete, false, 2)]
    [InlineData(TaskFilter.Incomplete, true, 1)]
    [InlineData(TaskFilter.OpenAndRecentlyClosed, true, 3)]
    [InlineData(TaskFilter.CompletedOnly, false, 1)]
    [InlineData(TaskFilter.All, false, 4)]
    [InlineData(TaskFilter.Incomplete, true, 4)]
    public async Task Each_count_is_the_number_of_rows_the_page_shows_with_that_value_alone_in_its_field(TaskFilter completion, bool isAny, int others)
    {
        FilterCondition[] conditions =
        [
            new() { Field = FilterField.Milestone, Operator = FilterOperator.Is, IsNo = true },
            new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.Done), nameof(WorkStatus.ToDo)] },
            new() { Field = FilterField.Requester, Operator = FilterOperator.IsNot, Values = [Written(_sara.Id)] },
            new() { Field = FilterField.Status, Operator = FilterOperator.IsNot, Values = [nameof(WorkStatus.ToDo)] },
        ];
        FilterGroup group = new() { IsAny = true, Conditions = [Of(FilterField.Assignee, Written(_mona.Id)), Of(FilterField.Status, nameof(WorkStatus.InProgress))] };
        FilterGroup where = new() { IsAny = isAny, Conditions = [.. conditions.Take(others)], Groups = others == conditions.Length ? [group] : [] };

        foreach (IReadOnlyList<FilterCondition> values in await ValuesAsync())
        {
            FilterValueCounts counts = await CountAsync(FormOf(values, new ProjectQuery { ProjectId = _project, Filter = completion, Where = where }));
            foreach (FilterCondition value in values)
            {
                FilterGroup alone = new() { IsAny = isAny, Conditions = [.. where.Conditions.Where(condition => condition.Field != value.Field), value], Groups = where.Groups };
                int shown = (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Filter = completion, Where = alone }, Ct)).Sections.Sum(section => section.Tasks.Count);
                Assert.True(shown == counts.Of(value), $"{value.Field} {string.Join(',', value.Values)}{value.Date?.Kind} none={value.HasNone} no={value.IsNo}: the page shows {shown}, counted {counts.Of(value)}.");
            }
        }
    }

    [Fact]
    public async Task A_Form_the_reader_may_not_see_named_is_not_told_of()
    {
        FilterValueCounts counts = await CountAsync(FormOf([Of(FilterField.Form)], new ProjectQuery { ProjectId = _project, Filter = TaskFilter.All }));

        Assert.True(counts.None > 0);
        Assert.DoesNotContain(Written(_hiddenForm), counts.Values.Keys);
    }

    [Theory]
    [InlineData(FilterField.Name)]
    [InlineData(FilterField.RoundCount)]
    [InlineData(FilterField.RelatedTo)]
    [InlineData(FilterField.WhoMustAct)]
    [InlineData(FilterField.Blocked)]
    [InlineData(FilterField.ProjectOwner)]
    public Task A_field_whose_values_are_not_counted_is_refused(FilterField field) =>
        TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => CountAsync(FormOf([Of(field)], new ProjectQuery { ProjectId = _project })));

    [Fact]
    public async Task Dates_that_are_unwritten_or_too_many_are_refused()
    {
        ValueCountForm form = FormOf([Of(FilterField.DueDate)], new ProjectQuery { ProjectId = _project });
        form.Dates = [new FilterDate { Kind = RelativeDay.On }];
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => CountAsync(form));

        form.Dates = Enumerable.Range(0, FilterRules.MAX_PARTS).Select(count => new FilterDate { Kind = RelativeDay.DaysAgo, Count = count }).ToList();
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => CountAsync(form));
    }

    [Fact]
    public async Task A_project_the_caller_may_not_read_is_refused()
    {
        long secret = await _mona.CreateProjectAsync("Plans", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject,
            () => _workspace.Server.Api<ITaskFilterService>(_sara.Browser).CountValuesAsync(FormOf([Of(FilterField.Status)], new ProjectQuery { ProjectId = secret }), Ct));
    }

    [Fact]
    public async Task Counting_over_the_limit_answers_without_counts_and_stops_in_the_database()
    {
        await using HasanaDbContext holder = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await holder.Database.BeginTransactionAsync(Ct);
        await holder.Database.ExecuteSqlAsync($"LOCK TABLE filled_forms", Ct);
        Task<FilterValueCounts> counting = CountAsync(FormOf([Of(FilterField.Form)], new ProjectQuery { ProjectId = _project }));
        await _workspace.Server.WaitForBlockedByAsync(holder);

        _workspace.Server.Clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.False(counting.IsCompleted);
        _workspace.Server.Clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True((await counting).IsUnknown);
        await _workspace.Server.WaitForNoneBlockedAsync();
    }

    [Fact]
    public async Task Leaving_stops_the_counting_in_the_database()
    {
        await using HasanaDbContext holder = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await holder.Database.BeginTransactionAsync(Ct);
        await holder.Database.ExecuteSqlAsync($"LOCK TABLE filled_forms", Ct);
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<FilterValueCounts> counting = _workspace.Server.Api<ITaskFilterService>(_mona.Browser)
            .CountValuesAsync(FormOf([Of(FilterField.Form)], new ProjectQuery { ProjectId = _project }), leaving.Token);
        await _workspace.Server.WaitForBlockedByAsync(holder);

        await leaving.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => counting);
        await _workspace.Server.WaitForNoneBlockedAsync();
    }

    private static string Written(long id) => id.ToInvariantString();

    private static FilterCondition Of(FilterField field, params string[] values) => new() { Field = field, Operator = FilterOperator.Is, Values = [.. values] };

    private static FilterCondition None(FilterCondition field)
    {
        field.HasNone = true;
        return field;
    }

    private static FilterCondition Size(params string[] options) =>
        new() { Field = FilterField.CustomField, CustomName = "Size", CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = [.. options] };

    private static ValueCountForm FormOf(IReadOnlyList<FilterCondition> values, ProjectQuery page)
    {
        FilterCondition field = values[0].Copy();
        (field.Values, field.HasNone, field.Date) = ([], false, null);
        return new ValueCountForm { Page = page, Field = field, Dates = values.Select(value => value.Date).OfType<FilterDate>().ToList() };
    }

    private Task<FilterValueCounts> CountAsync(ValueCountForm form) => _workspace.Server.Api<ITaskFilterService>(_mona.Browser).CountValuesAsync(form, Ct);

    /// <summary>Values of every field whose values are counted, a list for each field.</summary>
    private async Task<IReadOnlyList<IReadOnlyList<FilterCondition>>> ValuesAsync()
    {
        FilterChoices choices = await _workspace.Server.Api<ITaskFilterService>(_mona.Browser).GetChoicesAsync(_project, Ct);
        string[] people = [FilterValues.ME, Written(_mona.Id), Written(_sara.Id), Written(_workspace.Admin.Id)];
        string[] teams = [FilterValues.ME, Written(_art), Written(_print)];
        List<IReadOnlyList<FilterCondition>> values =
        [
            [.. choices.Fields[0].Options.Select(option => Size(option)), None(Size())],
        ];
        foreach (FilterField field in FilterFields.FieldsOf(FilterOf.Tasks).Where(field => FilterValueCounts.IsCounted(Of(field))))
        {
            FilterFieldShape shape = FilterFields.ShapeOf(Of(field));
            string[] names = shape.ValueType switch
            {
                FilterValueType.Person => people,
                FilterValueType.Team => teams,
                FilterValueType.Status => Enum.GetNames<WorkStatus>(),
                FilterValueType.ReviewState => Enum.GetNames<ReviewState>(),
                FilterValueType.DueVersusRequested => Enum.GetNames<DueVersusRequested>(),
                FilterValueType.ExpectedOutcome => Enum.GetNames<ExpectedOutcome>(),
                FilterValueType.Section => choices.Sections.Select(section => Written(section.Id)).ToArray(),
                FilterValueType.Tag => choices.Tags.Select(tag => Written(tag.Id)).ToArray(),
                FilterValueType.Form => [Written(_form)],
                _ => [],
            };
            values.Add(shape.Kind switch
            {
                FilterFieldKind.Flag => [Of(field), new FilterCondition { Field = field, Operator = FilterOperator.Is, IsNo = true }],
                FilterFieldKind.Date => [.. PERIODS.Select(kind => new FilterCondition { Field = field, Operator = FilterOperator.Is, Date = FilterDate.Of(kind) }), new FilterCondition { Field = field, Operator = FilterOperator.IsEmpty }],
                FilterFieldKind.Choice => [.. names.Select(name => Of(field, name)), None(Of(field))],
                _ => names.Select(name => Of(field, name)).ToList(),
            });
        }

        return values;
    }

    /// <summary>Gives the project 60 tasks that differ in every field counted, some of them listed beneath others, and subtasks it does not list itself.</summary>
    private async Task FillAsync(long hidden)
    {
        DateTimeOffset now = _workspace.Server.Clock.GetUtcNow();
        DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Database.ExecuteSqlAsync(
            $$"""
              INSERT INTO sections (project_id, name, position) SELECT {{_project}}, 'Section ' || n, n FROM generate_series(1, 3) n;
              INSERT INTO tags (name, colour) SELECT 'Tag ' || {{_project}} || '-' || n, 0 FROM generate_series(1, 4) n;
              INSERT INTO project_tags SELECT {{_project}}, id FROM tags WHERE name LIKE 'Tag ' || {{_project}} || '-%' AND name NOT LIKE '%-4';
              INSERT INTO custom_fields (project_id, name, kind, position, is_off_list) VALUES ({{_project}}, 'Size', 2, 1, false);
              INSERT INTO custom_field_options (custom_field_id, name, position) SELECT field.id, option.name, option.place FROM custom_fields field, (VALUES ('Large', 1), ('None', 2), ('Small', 3)) option (name, place) WHERE field.project_id = {{_project}};
              INSERT INTO forms (project_id, name, introduction, after_sending, audience, link_key, pace, name_ask, email_ask, is_offered, is_named_by_pattern, is_assigning_nobody, version, saves, saved_by_id, saved_at, search_text, has_lost_section)
              SELECT project, 'Form ' || project, '', '', 0, gen_random_uuid(), 0, 0, 0, false, false, false, 1, 0, {{_sara.Id}}, {{now}}, '', false FROM unnest(ARRAY[{{_project}}, {{hidden}}]) project;
              INSERT INTO tasks (project_id, name, description, description_version, status, position, created_at, closed_at, requested_date, due_date, start_date, original_due_date, push_count, shift_push_count, is_milestone, is_outside, assignee_id, assignee_team_id, requester_id, is_with_reviewers, search_text, name_search_text)
              SELECT {{_project}}, 'Task ' || n, '', 0, (ARRAY['ToDo', 'InProgress', 'Done', 'InReview', 'Done'])[1 + n % 5], n, {{now}} - n * interval '1 day', CASE WHEN n % 5 IN (2, 4) THEN {{now}} - (n / 2) * interval '1 day' END,
                     CASE WHEN n % 3 > 0 THEN {{today}} + n % 7 END, CASE WHEN n % 4 > 0 THEN {{today}} + n % 9 - 4 END, CASE WHEN n % 2 = 0 THEN {{today}} - n % 6 END, CASE WHEN n % 4 > 0 THEN {{today}} + n % 9 - 5 END, 0, 0, n % 11 = 0, n % 13 = 0,
                     CASE WHEN n % 4 = 1 THEN {{_mona.Id}} WHEN n % 4 = 2 THEN {{_sara.Id}} END, CASE WHEN n % 4 = 3 THEN (ARRAY[{{_art}}, {{_print}}])[1 + n % 2] END, CASE n % 3 WHEN 0 THEN {{_mona.Id}} WHEN 1 THEN {{_sara.Id}} END, false, '', ''
              FROM generate_series(1, 70) n;
              UPDATE tasks task SET parent_id = above.id FROM tasks above WHERE task.project_id = {{_project}} AND above.project_id = {{_project}} AND (task.position > 60 OR task.position IN (20, 31, 42, 43)) AND above.position = task.position % 6 + 1;
              INSERT INTO task_ancestors (task_id, ancestor_id) SELECT id, parent_id FROM tasks WHERE project_id = {{_project}} AND parent_id IS NOT NULL;
              INSERT INTO task_homes (task_id, project_id, section_id, position, is_expanded, did_own_task_when_project_deleted)
              SELECT task.id, task.project_id, section.id, task.position, false, false FROM tasks task LEFT JOIN sections section ON section.project_id = task.project_id AND section.position = task.position % 4 WHERE task.project_id = {{_project}} AND task.position <= 60;
              INSERT INTO task_followers (task_id, person_id) SELECT id, {{_mona.Id}} FROM tasks WHERE project_id = {{_project}} AND position % 3 = 0 UNION ALL SELECT id, {{_sara.Id}} FROM tasks WHERE project_id = {{_project}} AND position % 2 = 0;
              INSERT INTO task_tags (task_id, tag_id) SELECT task.id, tag.id FROM tasks task JOIN tags tag ON (task.position + tag.id) % 3 = 0 WHERE task.project_id = {{_project}} AND tag.name LIKE 'Tag ' || {{_project}} || '-%';
              INSERT INTO task_field_values (custom_field_id, task_id, search_text, option_id) SELECT field.id, task.id, '', option.id FROM tasks task JOIN custom_fields field ON field.project_id = task.project_id JOIN custom_field_options option ON option.custom_field_id = field.id WHERE task.project_id = {{_project}} AND option.position = task.position % 4;
              INSERT INTO work_reviews (task_id, version, state, has_stale_approval, is_objection_set_aside, is_return_held, approved_deliverable_count, needed_deliverable_count) SELECT id, 1, 1 + position % 4, position % 8 = 0, false, false, 0, 1 FROM tasks WHERE project_id = {{_project}} AND position % 2 = 0;
              INSERT INTO deliverables (review_id, name, is_optional, rule, is_awaited, search_text, type_name, link, verdicts_approve, verdicts_is_reject_hidden, verdicts_reject, verdicts_request_changes, stall_told_ids, is_let_go)
              SELECT review.id, 'File ' || n, false, 'All', false, '', 'Copy', '', 'Approve', false, 'Reject', 'Changes', ARRAY[]::bigint[], false FROM work_reviews review JOIN tasks task ON task.id = review.task_id CROSS JOIN generate_series(1, 2) n WHERE task.project_id = {{_project}};
              INSERT INTO review_reviewers (deliverable_id, person_id, is_required, is_awaited, stands_in_for_ids) SELECT deliverable.id, CASE WHEN deliverable.id % 3 = 0 THEN {{_mona.Id}} ELSE {{_sara.Id}} END, false, false, ARRAY[]::bigint[] FROM deliverables deliverable JOIN work_reviews review ON review.id = deliverable.review_id JOIN tasks task ON task.id = review.task_id WHERE task.project_id = {{_project}} AND task.position % 8 > 0;
              INSERT INTO expected_deliverables (task_id, name, note, state) SELECT id, 'Item', '', (position + n) % 3 FROM tasks, generate_series(1, 2) n WHERE project_id = {{_project}} AND position % 3 = 0;
              INSERT INTO due_date_pauses (task_id, paused_at) SELECT id, {{now}} FROM tasks WHERE project_id = {{_project}} AND position % 7 = 0;
              INSERT INTO filled_forms (task_id, form_id) SELECT task.id, form.id FROM tasks task JOIN forms form ON form.project_id = CASE WHEN task.position % 4 = 0 THEN {{hidden}} ELSE {{_project}} END WHERE task.project_id = {{_project}} AND task.position % 2 = 0;
              """, Ct);
        await _workspace.Server.OwnAsync(
            $"""
             SELECT 'sections' AS "table", id FROM sections WHERE project_id = {_project}
             UNION ALL SELECT 'custom_fields', id FROM custom_fields WHERE project_id = {_project}
             UNION ALL SELECT 'custom_field_options', option.id FROM custom_field_options option JOIN custom_fields field ON field.id = option.custom_field_id WHERE field.project_id = {_project}
             UNION ALL SELECT 'forms', id FROM forms WHERE project_id IN ({_project}, {hidden})
             UNION ALL SELECT 'tasks', id FROM tasks WHERE project_id = {_project}
             UNION ALL SELECT 'work_reviews', review.id FROM work_reviews review JOIN tasks task ON task.id = review.task_id WHERE task.project_id = {_project}
             UNION ALL SELECT 'deliverables', deliverable.id FROM deliverables deliverable JOIN work_reviews review ON review.id = deliverable.review_id JOIN tasks task ON task.id = review.task_id WHERE task.project_id = {_project}
             UNION ALL SELECT 'expected_deliverables', item.id FROM expected_deliverables item JOIN tasks task ON task.id = item.task_id WHERE task.project_id = {_project}
             """, Ct);
        _form = await db.Forms.Where(form => form.ProjectId == _project).Select(form => form.Id).SingleAsync(Ct);
        _hiddenForm = await db.Forms.Where(form => form.ProjectId == hidden).Select(form => form.Id).SingleAsync(Ct);
    }
}
