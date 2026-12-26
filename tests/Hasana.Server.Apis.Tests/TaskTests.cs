using AngleSharp.Html.Parser;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class TaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string PRIVATE_PERSON = "<span class=\"mention mention-private\" data-kind=\"person\"></span>";
    private const string PRIVATE_TASK = "<span class=\"mention mention-private\" data-kind=\"task\"></span>";
    private const string PRIVATE_PROJECT = "<span class=\"mention mention-private\" data-kind=\"project\"></span>";
    private const string PRIVATE_TEAM = "<span class=\"mention mention-private\" data-kind=\"team\"></span>";
    private const string PRIVATE_PORTFOLIO = "<span class=\"mention mention-private\" data-kind=\"portfolio\"></span>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Quick_add_captures_a_To_do_task_with_just_its_name()
    {
        long id = await _mona.QuickAddAsync(_project, "  Sketch the hero  ");

        TaskDetail task = await _mona.Tasks.GetTaskAsync(id, Ct);

        Assert.Equal((id, "Sketch the hero", string.Empty, WorkStatus.ToDo, _project, "Spring release", (long?)null), (task.Id, task.Name, task.Description, task.Status, task.ProjectId, task.ProjectName, task.ParentId));
        Assert.True(task.CanEdit);
        Assert.Empty(task.Subtasks);
    }

    [Fact]
    public async Task Quick_add_refuses_a_blank_name_a_section_of_another_project_and_an_unknown_project()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long otherSection = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = other, Name = "Design" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => _mona.QuickAddAsync(_project, "   "));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = otherSection, Name = "Sketch" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _mona.QuickAddAsync(TestWorkspace.UNKNOWN_ID, "Sketch"));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => _mona.QuickAddAsync(_project, new string('x', TaskItem.MAX_NAME_LENGTH + 1)));
    }

    [Fact]
    public async Task A_task_takes_a_name_and_a_Markdown_description_that_is_stored_as_written_and_shown_as_html()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        const string markdown = "Use **bold** lines\n\n- Front <b>raw</b>\n- Click [here](javascript:alert(1)) <script>alert(1)</script>";

        await _mona.RenameAsync(id, " Sketch the villain ");
        await _mona.DescribeAsync(id, markdown);

        TaskDetail task = await _mona.Tasks.GetTaskAsync(id, Ct);
        Assert.Equal(("Sketch the villain", markdown), (task.Name, task.Description));
        Assert.Contains("<strong>bold</strong>", task.DescriptionHtml);
        Assert.DoesNotContain("<script", task.DescriptionHtml);
        Assert.DoesNotContain("<b>", task.DescriptionHtml);
        Assert.DoesNotContain("javascript:", task.DescriptionHtml);
        Assert.Contains("&lt;script&gt;", task.DescriptionHtml);
    }

    [Fact]
    public async Task Text_as_the_editor_writes_it_is_stored_as_written_and_shows_each_format_and_the_typed_marks_as_typed()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        const string markdown = """
                                # One

                                ## Two

                                ### Three

                                **bold** *italic* ~~gone~~ `code` [site](https://example.com/a_b)

                                Typed \*\*stars\*\* \~\~waves\~\~ \<b> \[x]\(y) &#x20;

                                - \[ ] first
                                - second

                                1. third

                                > quoted

                                ```csharp
                                int a = 1;
                                ```

                                ---

                                | a |  b  |
                                | - | :-: |
                                | 1 |  2  |
                                """;

        await _mona.DescribeAsync(id, markdown);

        TaskDetail task = null!;
        await CodeWaits.UntilAsync(async () => (task = await _mona.Tasks.GetTaskAsync(id, Ct)).DescriptionHtml.Contains("code-keyword", StringComparison.Ordinal));
        Assert.Equal(markdown, task.Description);
        Assert.Equal("int a = 1;\n", new HtmlParser().ParseDocument(task.DescriptionHtml).QuerySelector("pre code")!.TextContent);
        Assert.All(
            [
                "One</h1>", "Two</h2>", "Three</h3>", "<strong>bold</strong> <em>italic</em> <del>gone</del>", ">code</code>", "href=\"https://example.com/a_b\"",
                "Typed **stars** ~~waves~~ &lt;b&gt; [x](y)", "<li>[ ] first</li>", "<ol", "third</li>", "<blockquote", "<hr", "<td",
            ],
            shown => Assert.Contains(shown, task.DescriptionHtml));
    }

    [Fact]
    public async Task Hasana_links_show_the_current_names_of_people_tasks_and_projects_and_a_missing_one_shows_as_private()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long other = await _mona.QuickAddAsync(_project, "Ink the hero");
        string markdown = $"[@old](hasana:person/{_mona.Id}) [#old](hasana:task/{other}) [old](hasana:project/{_project}) " +
                          $"[@gone](hasana:person/{TestWorkspace.UNKNOWN_ID}) [#gone](hasana:task/{TestWorkspace.UNKNOWN_ID}) [gone](hasana:project/{TestWorkspace.UNKNOWN_ID}) ![pic.png](hasana:attachment/{TestWorkspace.UNKNOWN_ID})";
        await _mona.DescribeAsync(id, markdown);

        string html = (await _mona.Tasks.GetTaskAsync(id, Ct)).DescriptionHtml;

        Assert.Equal(
            $"<p dir=\"ltr\"><a href=\"/people/{_mona.Id}\" class=\"mention\" data-kind=\"person\" dir=\"auto\">Mona Al-Saud</a> <a href=\"/projects/{_project}?task={other}\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#{other} Ink the hero</a> " +
            $"<a href=\"/projects/{_project}\" class=\"mention\" data-kind=\"project\" dir=\"auto\">Spring release</a> {PRIVATE_PERSON} {PRIVATE_TASK} {PRIVATE_PROJECT} <span class=\"mention mention-private\" data-kind=\"attachment\"></span></p>\n",
            html);
    }

    [Fact]
    public async Task A_team_mention_shows_the_current_team_name_and_a_missing_portfolio_or_team_shows_as_private()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        string markdown = $"[@old](hasana:team/{_art}) [@gone](hasana:team/{TestWorkspace.UNKNOWN_ID}) [Plan](hasana:portfolio/{TestWorkspace.UNKNOWN_ID})";
        await _mona.DescribeAsync(id, markdown);

        string html = (await _mona.Tasks.GetTaskAsync(id, Ct)).DescriptionHtml;

        Assert.Equal($"<p dir=\"ltr\"><a href=\"/teams/{_art}\" class=\"mention\" data-kind=\"team\" dir=\"auto\">Art</a> {PRIVATE_TEAM} {PRIVATE_PORTFOLIO}</p>\n", html);
    }

    [Fact]
    public async Task Who_may_not_change_the_task_is_refused_before_its_text_is_read()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        TaskDescriptionForm form = new() { TaskId = id, Description = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1) };

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => guest.Tasks.DescribeTaskAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionTooLong, () => _mona.Tasks.DescribeTaskAsync(form, Ct));
    }

    [Fact]
    public async Task A_description_with_a_table_of_too_many_cells_is_saved_and_edited_as_text()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        string table = $"a|b\n-|-\n{string.Concat(Enumerable.Repeat("|\n", 300))}{new string('|', 400)}";

        await _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = id, Description = table }, Ct);
        await _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = id, Description = $"{table}\n\nMore" }, Ct);

        TaskDetail task = await _mona.Tasks.GetTaskAsync(id, Ct);
        Assert.Equal($"{table}\n\nMore", task.Description);
        Assert.DoesNotContain("<table", task.DescriptionHtml);
    }

    [Fact]
    public async Task Editing_refuses_a_blank_name_an_overlong_description_and_an_unknown_task()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => _mona.RenameAsync(id, ""));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionTooLong,
            () => _mona.DescribeAsync(id, new string('x', TaskItem.MAX_DESCRIPTION_LENGTH + 1)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.RenameAsync(TestWorkspace.UNKNOWN_ID, "Sketch"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = TestWorkspace.UNKNOWN_ID, Description = "Ink" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_task_moves_among_To_do_In_progress_and_Done_in_any_order_by_hand()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        Assert.Equal(WorkStatus.ToDo, (await _mona.Tasks.GetTaskAsync(id, Ct)).Status);

        foreach (WorkStatus status in new[] { WorkStatus.InProgress, WorkStatus.Done, WorkStatus.ToDo, WorkStatus.Done, WorkStatus.InProgress, WorkStatus.ToDo })
        {
            await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = status }, Ct);
            Assert.Equal(status, (await _mona.Tasks.GetTaskAsync(id, Ct)).Status);
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatus, () => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = (WorkStatus)42 }, Ct));
    }

    [Theory]
    [InlineData(WorkStatus.InReview)]
    [InlineData(WorkStatus.AwaitingDecision)]
    [InlineData(WorkStatus.ChangesRequested)]
    [InlineData(WorkStatus.ReviewRejected)]
    [InlineData(WorkStatus.Approved)]
    [InlineData(WorkStatus.Rejected)]
    public async Task The_statuses_a_workflow_gives_are_not_set_by_hand_from_any_hand_set_status(WorkStatus status)
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        foreach (WorkStatus from in new[] { WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done })
        {
            await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = from }, Ct);

            await TestWorkspace.AssertRefusedAsync(Refusal.StatusNotSetByHand, () => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = status }, Ct));

            Assert.Equal(from, (await _mona.Tasks.GetTaskAsync(id, Ct)).Status);
        }
    }

    [Fact]
    public async Task A_task_a_review_approved_is_not_reopened_by_hand()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await _workspace.ApproveAsync(id, (_mona, sara));

        foreach (WorkStatus status in new[] { WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done })
            await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = status }, Ct));

        Assert.Equal(WorkStatus.Approved, (await _mona.Tasks.GetTaskAsync(id, Ct)).Status);
    }

    [Fact]
    public async Task Subtasks_are_ordered_and_move_among_their_siblings()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long first = await AddSubtaskAsync(id, "Outline");
        long second = await AddSubtaskAsync(id, "Ink");
        long third = await AddSubtaskAsync(id, "Colour");

        Assert.Equal(["Outline", "Ink", "Colour"], await SubtaskNamesAsync(id));
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = third, NeighbourId = first }, Ct);
        Assert.Equal(["Colour", "Outline", "Ink"], await SubtaskNamesAsync(id));
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = third, NeighbourId = first, IsAfterNeighbour = true }, Ct);
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = first, NeighbourId = second, IsAfterNeighbour = true }, Ct);
        Assert.Equal(["Colour", "Ink", "Outline"], await SubtaskNamesAsync(id));
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = second, NeighbourId = third }, Ct);
        Assert.Equal(["Ink", "Colour", "Outline"], await SubtaskNamesAsync(id));
    }

    [Fact]
    public async Task A_subtask_is_a_task_of_its_own_that_the_project_list_counts_but_does_not_list()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long subtask = await AddSubtaskAsync(id, "Outline");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = subtask, Status = WorkStatus.Done }, Ct);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(subtask, Ct);
        TaskRow row = Assert.Single((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks));

        Assert.Equal(((long?)id, _project, WorkStatus.Done), (detail.ParentId, detail.ProjectId, detail.Status));
        Assert.Equal((id, "Sketch", WorkStatus.ToDo, 1), (row.Id, row.Name, row.Status, row.SubtaskCount));
    }

    [Fact]
    public async Task A_subtasks_row_counts_its_own_subtasks()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long subtask = await AddSubtaskAsync(id, "Outline");
        await AddSubtaskAsync(subtask, "Pencil");
        await AddSubtaskAsync(subtask, "Ink");

        TaskRow row = Assert.Single((await _mona.Tasks.GetTaskAsync(id, Ct)).Subtasks);

        Assert.Equal((subtask, 2), (row.Id, row.SubtaskCount));
    }

    [Fact]
    public async Task Subtasks_refuse_a_blank_name_an_unknown_parent_and_moves_of_a_task_that_is_not_one()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => AddSubtaskAsync(id, " "));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => AddSubtaskAsync(TestWorkspace.UNKNOWN_ID, "Outline"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = id }, Ct));
    }

    [Theory]
    [InlineData(TeamRole.Guest)]
    [InlineData(null)]
    public async Task Anyone_who_does_not_work_on_the_project_reads_its_tasks_and_changes_none(TeamRole? role)
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long subtask = await AddSubtaskAsync(id, "Outline");
        TestWorkspace.Member person = role is { } teamRole
            ? await _workspace.AddPersonToAsync("Omar Haddad", (_art, teamRole))
            : await _workspace.AddPersonAsync("Omar Haddad");

        Assert.False((await person.Tasks.GetTaskAsync(id, Ct)).CanEdit);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => person.QuickAddAsync(_project, "Ink"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => person.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Ink" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => person.RenameAsync(id, "Ink"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => person.DescribeAsync(id, "Ink"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => person.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = WorkStatus.Done }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => person.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask }, Ct));
    }

    private Task<long> AddSubtaskAsync(long parentId, string name) =>
        _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private async Task<string[]> SubtaskNamesAsync(long taskId) =>
        (await _mona.Tasks.GetTaskAsync(taskId, Ct)).Subtasks.Select(subtask => subtask.Name).ToArray();
}
