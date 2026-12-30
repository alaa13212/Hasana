using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Copying a Task template to another project, and saving a task as one, on a Wednesday.</summary>
public sealed class TaskTemplateCopyTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    [Fact]
    public async Task A_copy_matches_fields_by_name_and_names_what_the_other_project_lacks()
    {
        long backlog = await Mona.CreateBacklogAsync("Ideas", Cast.ArtId);
        long points = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        long size = await Templates.AddFieldAsync(Cast.ProjectId, "Size");
        long theirs = await Templates.AddFieldAsync(backlog, "points");
        long urgent = await Templates.AddTagAsync(Cast.ProjectId, "Urgent");
        long id = await Templates.CreateAsync("Launch");
        long brief = await Templates.UploadAsync((id, "brief.png"));
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks[0].Description = $"![](hasana:attachment/{brief})";
            tasks[0].Fields = [new TemplateFieldForm { FieldId = points, Number = 5 }, new TemplateFieldForm { FieldId = size, Number = 1 }];
            tasks[0].TagIds = [urgent];
            tasks[0].FollowerIds = [Cast.Omar.Id];
            tasks[0].ProjectIds = [backlog];
            tasks[0].Files = [new TemplateFile("brief.png", brief)];
            (tasks[1].IsMilestone, tasks[1].DueAfter) = (true, 3);
            tasks[2].BlockedBy = [new TemplateTaskDependency(-1, DependencyType.FinishToStart)];
        });

        SavedTaskTemplate saved = await Templates.Of(Sami).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = id, ProjectId = backlog }, Ct);

        Assert.Equal(["Size"], saved.LeftOut.Fields);
        Assert.Equal(["Urgent"], saved.LeftOut.Tags);
        Assert.Equal(["Write"], saved.LeftOut.Milestones);
        TaskTemplateDetail copy = await Templates.Of(Mona).GetTemplateAsync(saved.TemplateId, Ct);
        Assert.Equal(("Launch", backlog, 3), (copy.Name, copy.Project.Id, copy.Tasks.Count));
        TemplateTaskView launch = copy.Tasks[0];
        Assert.Equal((theirs, 5m, Cast.Omar.Id, 0), (Assert.Single(launch.Fields).FieldId, launch.Fields[0].Number, Assert.Single(launch.Followers).Id, launch.Projects.Count));
        long file = Assert.Single(launch.Files).Id;
        Assert.Contains($"hasana:attachment/{file}", launch.Description);
        Assert.NotEqual(brief, file);
        Assert.Equal((false, 3, copy.Tasks[1].Id), (copy.Tasks[1].IsMilestone, copy.Tasks[1].DueAfter, Assert.Single(copy.Tasks[2].BlockedBy).BlockingKey));

        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);
        Assert.Equal("brief.png", Assert.Single((await Templates.Of(Mona).GetTemplateAsync(saved.TemplateId, Ct)).Tasks[0].Files).Name);
    }

    [Fact]
    public async Task A_template_is_copied_only_by_who_reads_it_and_works_on_the_other_project()
    {
        long other = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long hidden = await Mona.CreateProjectAsync("Hidden", (Cast.ArtId, ItemVisibility.Private));
        long id = await Templates.CreateAsync("Launch");
        long secret = await Templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Secret" }, Ct);

        await AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, (id, other));
        await AssertRefusedAsync(Refusal.UnknownProject, (id, hidden));
        await AssertRefusedAsync(Refusal.UnknownTaskTemplate, (secret, other));
        await AssertRefusedAsync(Refusal.MissingTemplateProject, (id, null));

        Task AssertRefusedAsync(Refusal expected, (long TemplateId, long? ProjectId) copy) =>
            TestWorkspace.AssertRefusedAsync(expected, () => Templates.Of(Cast.Omar).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = copy.TemplateId, ProjectId = copy.ProjectId }, Ct));
    }

    [Fact]
    public async Task A_task_saved_as_a_template_gives_it_everything_a_template_holds_and_stays_as_it_is()
    {
        long points = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        long urgent = await Templates.AddTagAsync(Cast.ProjectId, "Urgent");
        long second = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Autumn launch");
        long write = await SubtaskAsync(task, "Write");
        long draft = await SubtaskAsync(write, "Draft");
        long ship = await SubtaskAsync(task, "Ship");
        await Mona.AssignAsync(write, Sami.Id);
        await SetDatesAsync(task, (WEDNESDAY.AddDays(4), WEDNESDAY.AddDays(6)));
        await SetDatesAsync(draft, (null, WEDNESDAY.AddDays(1)));
        await SetDatesAsync(ship, (null, WEDNESDAY.AddDays(7)));
        await Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = ship, IsMilestone = true }, Ct);
        await Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.Yearly }, Ct);
        await Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = points, Number = 5 }, Ct);
        await Mona.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = urgent }, Ct);
        await Cast.Omar.Followers.FollowTaskAsync(task, Ct);
        await Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = second }, Ct);
        await Cast.Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = ship, OtherTaskId = write, Direction = DependencyDirection.BlockedBy, Type = DependencyType.StartToStart }, Ct);
        await new AttachmentCalls(Cast.Workspace, Mona).UploadAsync(new AttachmentPlace { TaskId = task }, "brief.png");
        await Cast.Workspace.Server.Api<ICommentService>(Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Never held" }, Ct);
        await Cast.Workspace.SetStatusDirectlyAsync(draft, WorkStatus.Rejected);
        TaskDetail before = await Mona.Tasks.GetTaskAsync(task, Ct);

        SavedTaskTemplate saved = await Templates.Of(Sami).SaveTaskAsTemplateAsync(new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = " Launch " }, Ct);

        Assert.True(saved.LeftOut.IsNothing);
        TaskTemplateDetail template = await Templates.Of(Mona).GetTemplateAsync(saved.TemplateId, Ct);
        Assert.Equal("Launch", template.Name);
        Assert.Equal(
            [
                (0, "Autumn launch", (int?)0, (int?)2, false, TemplateAssigneeKind.Nobody),
                (1, "Write", null, null, false, TemplateAssigneeKind.Person),
                (2, "Draft", null, 0, false, TemplateAssigneeKind.Nobody),
                (1, "Ship", null, 3, true, TemplateAssigneeKind.Nobody),
            ],
            template.Tasks.Select(held => (held.Depth, held.Name, held.StartAfter, held.DueAfter, held.IsMilestone, held.Assignee.Kind)));
        TemplateTaskView launch = template.Tasks[0];
        Assert.Equal((RepeatKind.Yearly, 5m, "Urgent", "Second", "brief.png"),
            (launch.Repeat!.Value.Kind, Assert.Single(launch.Fields).Number, Assert.Single(launch.Tags).Name, Assert.Single(launch.Projects).Name, Assert.Single(launch.Files).Name));
        Assert.Contains(launch.Followers, follower => follower.Id == Cast.Omar.Id);
        Assert.Equal(new TemplateTaskDependency(template.Tasks[1].Id, DependencyType.StartToStart), Assert.Single(template.Tasks[3].BlockedBy));
        TaskDetail after = await Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((before.DueDate, before.StartDate, before.Homes.Count, before.Attachments!.Count, before.Subtasks.Count), (after.DueDate, after.StartDate, after.Homes.Count, after.Attachments!.Count, after.Subtasks.Count));
    }

    [Fact]
    public async Task Without_a_Start_date_the_days_count_from_the_day_the_task_was_made()
    {
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Launch");
        await SetDatesAsync(task, (null, WEDNESDAY.AddDays(4)));
        Cast.MoveTo(WEDNESDAY.AddDays(7));

        SavedTaskTemplate saved = await Templates.Of(Mona).SaveTaskAsTemplateAsync(new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = "Launch" }, Ct);

        Assert.Equal(2, (await Templates.Of(Mona).GetTemplateAsync(saved.TemplateId, Ct)).Tasks[0].DueAfter);
    }

    [Fact]
    public async Task A_task_is_saved_as_a_template_only_in_a_project_it_is_in_by_who_works_on_it()
    {
        long second = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Launch");

        await AssertRefusedAsync(Refusal.TaskNotInProject, (Mona, new TaskAsTemplateForm { TaskId = task, ProjectId = second, Name = "Launch" }));
        await AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, (Cast.Omar, new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = "Launch" }));
        await AssertRefusedAsync(Refusal.UnknownTask, (Mona, new TaskAsTemplateForm { TaskId = TestWorkspace.UNKNOWN_ID, ProjectId = second, Name = "Launch" }));
        await AssertRefusedAsync(Refusal.MissingTaskTemplateName, (Mona, new TaskAsTemplateForm { TaskId = task, ProjectId = Cast.ProjectId, Name = " " }));

        Task AssertRefusedAsync(Refusal expected, (TestWorkspace.Member Member, TaskAsTemplateForm Form) save) =>
            TestWorkspace.AssertRefusedAsync(expected, () => Templates.Of(save.Member).SaveTaskAsTemplateAsync(save.Form, Ct));
    }

    [Fact]
    public async Task What_a_person_may_not_read_of_a_task_is_neither_told_to_them_nor_in_the_template()
    {
        long secret = await Cast.Lina.CreateProjectAsync("Secret", (Cast.StudioId, ItemVisibility.Private));
        long votes = await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Votes", Kind = CustomFieldKind.Number }, Ct);
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Launch");
        await Cast.Lina.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await Cast.Lina.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = votes, Number = 5 }, Ct);
        Assert.Equal([Cast.ProjectId], (await Sami.Tasks.GetTaskAsync(task, Ct)).Homes.Select(home => home.ProjectId));

        SavedTaskTemplate his = await Templates.Of(Sami).SaveTaskAsTemplateAsync(AsTemplate(task), Ct);
        SavedTaskTemplate hers = await Templates.Of(Cast.Lina).SaveTaskAsTemplateAsync(AsTemplate(task), Ct);

        Assert.True(his.LeftOut.IsNothing);
        TemplateTaskView held = (await Templates.Of(Cast.Lina).GetTemplateAsync(his.TemplateId, Ct)).Tasks[0];
        Assert.Equal((0, 0, 0), (held.Projects.Count, held.PrivateProjectCount, held.Fields.Count));
        Assert.Equal("Secret", Assert.Single((await Templates.Of(Cast.Lina).GetTemplateAsync(hers.TemplateId, Ct)).Tasks[0].Projects).Name);
    }

    [Fact]
    public async Task A_file_still_scanning_is_left_out_of_a_copy_and_of_a_saved_task_with_what_shows_it()
    {
        long other = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long id = await Templates.CreateAsync("Launch");
        long ofTemplate = await Templates.UploadAsync((id, "brief.png"));
        await Templates.SaveAsync((Mona, id), tasks => (tasks[0].Description, tasks[0].Files) = (Showing(ofTemplate), [new TemplateFile("brief.png", ofTemplate)]));
        long task = await Mona.QuickAddAsync(Cast.ProjectId, "Launch");
        long ofTask = await new AttachmentCalls(Cast.Workspace, Mona).UploadAsync(new AttachmentPlace { TaskId = task }, "brief.png");
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Description, Showing(ofTask)), Ct);

        await SetScanAsync(ofTemplate, ScanState.Scanning);
        await SetScanAsync(ofTask, ScanState.Scanning);

        await AssertLeftOutAsync(await Templates.Of(Mona).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = id, ProjectId = other }, Ct));
        await AssertLeftOutAsync(await Templates.Of(Mona).SaveTaskAsTemplateAsync(AsTemplate(task), Ct));

        static string Showing(long fileId) => $"See ![](hasana:attachment/{fileId})";

        async Task AssertLeftOutAsync(SavedTaskTemplate saved)
        {
            Assert.Equal(["brief.png"], saved.LeftOut.Files);
            TemplateTaskView held = (await Templates.Of(Mona).GetTemplateAsync(saved.TemplateId, Ct)).Tasks[0];
            Assert.Equal(("See", 0), (held.Description.Trim(), held.Files.Count));
        }
    }

    [Fact]
    public async Task Work_for_another_team_counts_its_Requested_date_as_the_Due_date_and_no_date_goes_past_999_days()
    {
        AirTeam air = await Templates.AddAirAsync();
        long asked = await Mona.QuickAddAsync(Cast.ProjectId, "Ask Air");
        await Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, TeamId = air.Id }, Ct);
        await Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = asked, Date = WEDNESDAY.AddDays(4) }, Ct);
        long far = await Mona.QuickAddAsync(Cast.ProjectId, "Far away");
        await SetDatesAsync(far, (null, WEDNESDAY.AddYears(10)));
        Assert.Equal((null, WEDNESDAY.AddDays(4)), ((await Mona.Tasks.GetTaskAsync(asked, Ct)).DueDate, (await Mona.Tasks.GetTaskAsync(asked, Ct)).RequestedDate));

        Assert.Equal((2, 999), (await DueAfterAsync(asked), await DueAfterAsync(far)));

        async Task<int?> DueAfterAsync(long taskId) =>
            (await Templates.Of(Mona).GetTemplateAsync((await Templates.Of(Mona).SaveTaskAsTemplateAsync(AsTemplate(taskId), Ct)).TemplateId, Ct)).Tasks[0].DueAfter;
    }

    [Fact]
    public async Task A_copy_waits_for_a_change_of_the_template_and_is_refused_once_that_deleted_it()
    {
        long other = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long id = await Templates.CreateAsync("Launch");
        await Templates.SaveAsync((Mona, id), tasks => tasks[0].Description = "First");
        TaskTemplateDetail copied = null!;
        await Cast.Workspace.WhileHeldAsync($"""
            SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE;
            UPDATE task_template_tasks SET description = 'Second' WHERE task_template_id = {id}
            """, async () => copied = await Templates.Of(Mona).GetTemplateAsync((await CopyAsync()).TemplateId, Ct));
        Assert.All(copied.Tasks, task => Assert.Equal("Second", task.Description));

        Refusal? outcome = null;
        await Cast.Workspace.WhileHeldAsync($"""
            SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE;
            DELETE FROM task_templates WHERE id = {id}
            """, async () => outcome = await TestWorkspace.OutcomeAsync(CopyAsync));

        Assert.Equal(Refusal.UnknownTaskTemplate, outcome);
        Assert.Single((await Templates.Of(Mona).GetTemplatesAsync(other, Ct)).Templates);

        Task<SavedTaskTemplate> CopyAsync() => Templates.Of(Mona).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = id, ProjectId = other }, Ct);
    }

    private TaskAsTemplateForm AsTemplate(long taskId) => new() { TaskId = taskId, ProjectId = Cast.ProjectId, Name = "Launch" };

    private Task<long> SubtaskAsync(long parentId, string name) => Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private Task SetDatesAsync(long taskId, (DateOnly? Start, DateOnly Due) dates) =>
        Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = taskId, Start = dates.Start is null ? null : new DateUpdate(dates.Start), Due = new DateUpdate(dates.Due) }, Ct);
}
