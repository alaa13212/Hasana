using System.Net;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Attachments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Task template holds besides names, dates and assignees, and the tasks made from it; Sami works only in Art, and Mona in Air too.</summary>
public sealed class TaskTemplatePartsTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private AirTeam _air = null!;

    [Fact]
    public async Task A_template_keeps_every_part_of_its_tasks_and_a_task_made_from_it_starts_with_them()
    {
        long points = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        long urgent = await Templates.AddTagAsync(Cast.ProjectId, "Urgent");
        long second = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long id = await Templates.CreateAsync("Launch");
        long brief = await Templates.UploadAsync((id, "brief.png"));
        TaskTemplateForm form = await Templates.FormAsync(Mona, id);
        form.Tasks[0].DueAfter = 2;
        form.Tasks[0].Repeat = RepeatPatternForm.Of(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday]));
        form.Tasks[0].Fields = [new TemplateFieldForm { FieldId = points, Number = 5 }];
        form.Tasks[0].TagIds = [urgent];
        form.Tasks[0].FollowerIds = [Cast.Omar.Id];
        form.Tasks[0].ProjectIds = [second];
        form.Tasks[0].Files = [new TemplateFile("brief.png", brief), new TemplateFile("Guide", Url: "https://guide.example/")];
        form.Tasks.Add(new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" });
        form.Tasks.Add(new TemplateTaskForm { Key = -2, Depth = 1, Name = "Ship", DueAfter = 3, IsMilestone = true, BlockedBy = [new TemplateTaskDependency(-1, DependencyType.StartToStart)] });
        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);

        TaskTemplateDetail template = await Templates.Of(Sami).GetTemplateAsync(id, Ct);
        TemplateTaskView launch = template.Tasks[0];
        Assert.Equal((RepeatKind.Weekly, DayOfWeek.Monday), (launch.Repeat!.Value.Kind, Assert.Single(launch.Repeat.Value.Weekdays)));
        Assert.Equal((points, 5m), (Assert.Single(launch.Fields).FieldId, launch.Fields[0].Number));
        Assert.Equal(("Urgent", "Omar Haddad", "Second", 0), (Assert.Single(launch.Tags).Name, Assert.Single(launch.Followers).Name, Assert.Single(launch.Projects).Name, launch.PrivateProjectCount));
        Assert.Equal([("brief.png", null), ("Guide", "https://guide.example/")], launch.Files.Select(file => (file.Name, file.Url)));
        Assert.True(template.Tasks[2].IsMilestone);
        Assert.Equal(new TemplateTaskDependency(template.Tasks[1].Id, DependencyType.StartToStart), Assert.Single(template.Tasks[2].BlockedBy));

        TaskFromTemplate made = await Templates.MakeAsync(Mona, id);
        TaskDetail task = await ReadAsync(made.TaskId);
        Assert.True(made.LeftOut.IsNothing);
        Assert.Equal((RepeatKind.Weekly, new DateOnly(2026, 12, 20)), (task.Repeat!.Pattern.Kind, task.Repeat.ScheduledDate));
        Assert.Equal(5m, Assert.Single(task.Fields, field => field.FieldId == points).Number);
        Assert.Equal(("Urgent", Cast.Omar.Id), (Assert.Single(task.Tags).Name, Assert.Single(task.Followers).Id));
        Assert.Equal([Cast.ProjectId, second], task.Homes.Select(home => home.ProjectId).Order());
        Assert.Equal(["brief.png", "Guide"], task.Attachments!.Select(file => file.Name));
        TaskDetail ship = await ReadAsync(task.Subtasks[1].Id);
        Assert.Equal((true, new DateOnly(2026, 12, 21), (DateOnly?)null), (ship.IsMilestone, ship.DueDate, ship.OriginalDueDate));
        Assert.Equal(("Write", DependencyType.StartToStart), (Assert.Single(ship.Dependencies.BlockingTasks).Name, ship.Dependencies.BlockingTasks[0].Type));
    }

    [Fact]
    public async Task A_save_changes_the_parts_of_a_task_in_place_and_takes_off_those_no_longer_there()
    {
        long points = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        long id = await Templates.CreateAsync("Launch");
        long first = await Templates.UploadAsync((id, "first.png"));
        long second = await Templates.UploadAsync((id, "second.png"));
        TaskTemplateForm form = await Templates.FormAsync(Mona, id);
        form.Tasks[0].Fields = [new TemplateFieldForm { FieldId = points, Number = 5 }];
        form.Tasks[0].Files = [new TemplateFile("first.png", first), new TemplateFile("second.png", second)];
        form.Tasks.Add(new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" });
        form.Tasks.Add(new TemplateTaskForm { Key = -2, Depth = 1, Name = "Ship", BlockedBy = [new TemplateTaskDependency(-1, DependencyType.FinishToStart)] });
        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);

        form = await Templates.FormAsync(Mona, id);
        form.Tasks[0].Fields[0].Number = 8;
        form.Tasks[0].Files.RemoveAt(0);
        form.Tasks[2].BlockedBy = [new TemplateTaskDependency(form.Tasks[1].Key, DependencyType.FinishToFinish)];
        await Templates.Of(Sami).ChangeTemplateAsync(form, Ct);
        TaskTemplateDetail changed = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal((8m, second), (Assert.Single(changed.Tasks[0].Fields).Number, Assert.Single(changed.Tasks[0].Files).Id));
        Assert.Equal(DependencyType.FinishToFinish, Assert.Single(changed.Tasks[2].BlockedBy).Type);

        form = await Templates.FormAsync(Mona, id);
        form.Tasks[0].Fields.Clear();
        form.Tasks.RemoveAt(1);
        form.Tasks[1].BlockedBy.Clear();
        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);
        changed = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal((0, 0, "Ship"), (changed.Tasks[0].Fields.Count, changed.Tasks[1].BlockedBy.Count, changed.Tasks[1].Name));
    }

    [Fact]
    public async Task A_template_refuses_parts_no_task_can_have()
    {
        long backlog = await Mona.CreateBacklogAsync("Ideas", Cast.ArtId);
        long inBacklog = await Templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = backlog, Name = "Idea" }, Ct);
        long secret = await _air.Huda.CreateProjectAsync("Secret", (_air.Id, ItemVisibility.Private));
        long foreign = await Templates.AddFieldAsync(await Mona.CreateProjectAsync("Second", Cast.ArtId), "Size");
        long airing = await _air.Huda.CreateProjectAsync("Airing", _air.Id);
        long id = await Templates.CreateAsync("Launch");
        long sams = await Templates.UploadAsync((id, "sami.png"), Sami);
        RepeatPatternForm weekly = RepeatPatternForm.Of(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday]));

        await AssertRefusedAsync(Refusal.RepeatNeedsDueDate, tasks => tasks[0].Repeat = weekly);
        await AssertRefusedAsync(Refusal.RepeatNeedsWeekdays, tasks => (tasks[0].DueAfter, tasks[0].Repeat) = (1, new RepeatPatternForm()));
        await AssertRefusedAsync(Refusal.RepeatAboveOrBelow, tasks => (tasks[0].DueAfter, tasks[0].Repeat, tasks[2].DueAfter, tasks[2].Repeat) = (1, weekly, 1, weekly));
        await AssertRefusedAsync(Refusal.StartDateNotOnMilestone, tasks => (tasks[1].IsMilestone, tasks[1].StartAfter, tasks[1].DueAfter) = (true, 1, 2));
        await AssertRefusedAsync(Refusal.FieldNotOnTask, tasks => tasks[0].Fields = [new TemplateFieldForm { FieldId = foreign, Number = 1 }]);
        await AssertRefusedAsync(Refusal.UnknownField, tasks => tasks[0].Fields = [new TemplateFieldForm { FieldId = TestWorkspace.UNKNOWN_ID, Number = 1 }]);
        await AssertRefusedAsync(Refusal.UnknownTag, tasks => tasks[0].TagIds = [TestWorkspace.UNKNOWN_ID]);
        await AssertRefusedAsync(Refusal.UnknownPerson, tasks => tasks[0].FollowerIds = [TestWorkspace.UNKNOWN_ID]);
        await AssertRefusedAsync(Refusal.UnknownAttachment, tasks => tasks[0].Files = [new TemplateFile("sami.png", sams)]);
        await AssertRefusedAsync(Refusal.InvalidLink, tasks => tasks[0].Files = [new TemplateFile("Bad", Url: "nowhere")]);
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, tasks => tasks[1].BlockedBy = [new TemplateTaskDependency(TestWorkspace.UNKNOWN_ID, DependencyType.FinishToStart)]);
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, tasks => tasks[0].BlockedBy = [new TemplateTaskDependency(-1, DependencyType.FinishToStart)]);
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, tasks => tasks[1].BlockedBy = [new TemplateTaskDependency(tasks[0].Key, DependencyType.FinishToStart)]);
        await AssertRefusedAsync(Refusal.DependencyCycle, tasks => (tasks[1].BlockedBy, tasks[2].BlockedBy) = ([new TemplateTaskDependency(-2, DependencyType.FinishToStart)], [new TemplateTaskDependency(-1, DependencyType.StartToStart)]));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates.SaveAsync((Sami, id), tasks => tasks[0].ProjectIds = [airing]));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Templates.SaveAsync((Sami, id), tasks => tasks[0].ProjectIds = [secret]));
        await TestWorkspace.AssertRefusedAsync(Refusal.MilestoneNeedsDeliveryProject, () => Templates.SaveAsync((Mona, inBacklog), tasks => tasks[0].IsMilestone = true));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates.UploadAsync((id, "omar.png"), Cast.Omar));

        Task AssertRefusedAsync(Refusal expected, Action<List<TemplateTaskForm>> change) => TestWorkspace.AssertRefusedAsync(expected, () => Templates.SaveAsync((Mona, id), change));
    }

    [Fact]
    public async Task What_the_user_may_not_use_or_is_gone_is_left_out_and_named()
    {
        long airing = await _air.Huda.CreateProjectAsync("Airing", _air.Id);
        long secret = await _air.Huda.CreateProjectAsync("Secret", (_air.Id, ItemVisibility.Private));
        long points = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        long length = await Templates.AddFieldAsync(airing, "Length");
        long urgent = await Templates.AddTagAsync(Cast.ProjectId, "Urgent");
        long live = await Templates.AddTagAsync(airing, "Live");
        long id = await Templates.CreateAsync("Launch");
        long brief = await Templates.UploadAsync((id, "brief.png"));
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks[0].Fields = [new TemplateFieldForm { FieldId = points, Number = 5 }, new TemplateFieldForm { FieldId = length, Number = 9 }];
            tasks[0].TagIds = [urgent, live];
            tasks[0].FollowerIds = [Cast.Omar.Id, Cast.Dina.Id];
            tasks[0].ProjectIds = [airing, secret];
            tasks[0].Files = [new TemplateFile("brief.png", brief)];
            tasks[1].Fields = [new TemplateFieldForm { FieldId = length, Number = 3 }];
            tasks[2].TagIds = [live];
        });
        await Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = points, IsListed = false }, Ct);
        await Mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = Cast.ProjectId, TagId = urgent }, Ct);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Cast.Omar.Id, Ct);
        await SetScanAsync(brief, ScanState.Scanning);

        TemplateTaskView seen = (await Templates.Of(Sami).GetTemplateAsync(id, Ct)).Tasks[0];
        Assert.Equal(("Airing", 1), (Assert.Single(seen.Projects).Name, seen.PrivateProjectCount));
        TaskFromTemplate made = await Templates.MakeAsync(Sami, id);
        TaskDetail task = await ReadAsync(made.TaskId);

        Assert.Equal((["Airing"], 1), (made.LeftOut.Projects, made.LeftOut.PrivateProjectCount), Comparing);
        Assert.Equal((["Points"], ["Urgent"], ["Omar Haddad"], ["brief.png"]), (made.LeftOut.Fields, made.LeftOut.Tags, made.LeftOut.Followers, made.LeftOut.Files), ComparingAll);
        Assert.Equal((Cast.ProjectId, 0, 0, Cast.Dina.Id), (Assert.Single(task.Homes).ProjectId, task.Tags.Count, task.Attachments!.Count, Assert.Single(task.Followers).Id));

        await Templates.SaveAsync((Sami, id), tasks => tasks[0].TagIds.Clear());
        Assert.Equal(2, (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks[0].Projects.Count);

        static bool Comparing((IReadOnlyList<string> Names, int Count) expected, (IReadOnlyList<string> Names, int Count) actual) =>
            expected.Names.SequenceEqual(actual.Names) && expected.Count == actual.Count;

        static bool ComparingAll((IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>) expected, (IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>) actual) =>
            expected.Item1.SequenceEqual(actual.Item1) && expected.Item2.SequenceEqual(actual.Item2) && expected.Item3.SequenceEqual(actual.Item3) && expected.Item4.SequenceEqual(actual.Item4);
    }

    [Fact]
    public async Task A_task_for_another_team_has_no_Repeat_and_a_Milestone_for_a_team_does_not_land_in_its_Intake()
    {
        long id = await Templates.CreateAsync("Launch");
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            (tasks[0].DueAfter, tasks[0].Assignee) = (2, TemplateAssignee.Team(_air.Id));
            tasks[0].Repeat = RepeatPatternForm.Of(new RepeatPattern(RepeatKind.Yearly, RepeatUnit.Day, 1, []));
            (tasks[1].DueAfter, tasks[1].IsMilestone, tasks[1].Assignee) = (2, true, TemplateAssignee.Team(_air.Id));
        });

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Equal((null, new DateOnly(2026, 12, 20), _air.Id), (task.Repeat, task.RequestedDate, task.AssigneeTeam?.Id));
        TaskDetail milestone = await ReadAsync(task.Subtasks[0].Id);
        Assert.Equal((true, new DateOnly(2026, 12, 20), _air.Id, null), (milestone.IsMilestone, milestone.DueDate, milestone.AssigneeTeam?.Id, milestone.Requester?.Id));
        Assert.Equal(1, await Workspace.ToldAsync(_air.Huda, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task The_attachments_of_a_made_task_are_its_own_and_its_description_shows_them()
    {
        long id = await Templates.CreateAsync("Launch");
        long brief = await Templates.UploadAsync((id, "brief.png"));
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks[0].Description = $"![](hasana:attachment/{brief}?size=small)";
            tasks[0].Files = [new TemplateFile("brief.png", brief)];
        });
        TaskDetail kept = await ReadAsync(await Templates.UseAsync(Sami, id));
        TaskDetail changed = await ReadAsync(await Templates.UseAsync(Sami, id));
        long copy = Assert.Single(kept.Attachments!).Id;
        long removed = Assert.Single(changed.Attachments!).Id;
        AttachmentCalls files = new(Workspace, Mona);

        Assert.Contains($"hasana:attachment/{copy}?size=small", kept.Description);
        Assert.Equal((Sami.Id, brief != copy), (kept.Attachments![0].AddedBy.Id, true));
        await files.Service.RemoveAsync(removed, Ct);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await files.DownloadStatusAsync(brief), await files.DownloadStatusAsync(copy)));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => files.Service.RemoveAsync(brief, Ct));
        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (await files.DownloadStatusAsync(brief), await files.DownloadStatusAsync(copy)));
    }

    [Theory]
    [InlineData(ScanState.Scanning)]
    [InlineData(ScanState.Unscannable)]
    public async Task A_file_still_scanning_or_blocked_is_not_shown_by_the_description_of_the_made_task(ScanState scan)
    {
        long id = await Templates.CreateAsync("Launch");
        long brief = await Templates.UploadAsync((id, "brief.png"));
        long plan = await Templates.UploadAsync((id, "plan.pdf"));
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks[0].Description = $"Before ![](hasana:attachment/{brief}?size=small) and [plan](hasana:attachment/{plan}) after";
            tasks[0].Files = [new TemplateFile("brief.png", brief), new TemplateFile("plan.pdf", plan)];
        });
        await SetScanAsync(brief, scan);

        TaskFromTemplate made = await Templates.MakeAsync(Mona, id);

        TaskDetail task = await ReadAsync(made.TaskId);
        Assert.Equal(["brief.png"], made.LeftOut.Files);
        Assert.Equal($"Before  and [plan.pdf](hasana:attachment/{Assert.Single(task.Attachments!).Id}) after", task.Description);
    }

    [Fact]
    public async Task Nobody_is_told_apart_of_a_subtask_whose_parent_they_are_given_too()
    {
        long id = await Templates.CreateAsync("Launch");
        TemplateAssignee sami = TemplateAssignee.Person(Sami.Id, Cast.ArtId);
        TemplateAssignee dina = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId);
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks.Add(new TemplateTaskForm { Depth = 1, Name = "Ship" });
            tasks.Add(new TemplateTaskForm { Depth = 2, Name = "Pack" });
            foreach ((TemplateTaskForm task, TemplateAssignee assignee) in tasks.Zip([sami, sami, sami, dina, sami]))
                task.Assignee = assignee;
        });

        await Templates.UseAsync(Mona, id);

        Assert.Equal((2, 1), (await Workspace.ToldAsync(Sami, NoticeKind.Assigned), await Workspace.ToldAsync(Cast.Dina, NoticeKind.Assigned)));
    }

    [Fact]
    public async Task A_template_given_another_project_while_a_task_waits_to_be_made_from_it_makes_none()
    {
        long second = await Mona.CreateProjectAsync("Second", Cast.ArtId);
        long id = await Templates.CreateAsync("Launch");
        long launch = (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks[0].Id;
        Refusal? outcome = null;

        await Workspace.WhileHeldAsync($"""
            SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE;
            INSERT INTO template_task_projects (task_template_task_id, project_id) VALUES ({launch}, {second})
            """, async () => outcome = await TestWorkspace.OutcomeAsync(() => Templates.UseAsync(Mona, id)));

        Assert.Equal(Refusal.TaskTemplateSavedMeanwhile, outcome);
        Assert.Equal([Cast.ProjectId, second], (await ReadAsync(await Templates.UseAsync(Mona, id))).Homes.Select(home => home.ProjectId).Order());
    }

    [Fact]
    public async Task Files_of_a_template_open_for_whoever_reads_its_project_and_an_unsaved_one_only_for_its_uploader()
    {
        long hidden = await Mona.CreateProjectAsync("Hidden", (Cast.ArtId, ItemVisibility.Private));
        long id = await Templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Launch" }, Ct);
        long brief = await Templates.UploadAsync((id, "brief.png"));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await StatusAsync(Mona), await StatusAsync(Sami)));
        await Templates.SaveAsync((Mona, id), tasks => tasks[0].Files = [new TemplateFile("brief.png", brief)]);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await StatusAsync(Sami), await StatusAsync(Cast.Omar)));
        Assert.Equal("brief.png", Assert.Single((await new AttachmentCalls(Workspace, Sami).Service.GetRunAsync(brief, Ct)).Files).Name);

        Task<HttpStatusCode> StatusAsync(TestWorkspace.Member member) => new AttachmentCalls(Workspace, member).DownloadStatusAsync(brief);
    }

    [Fact]
    public async Task Each_assignee_of_a_subtask_is_told_of_it_as_by_hand_and_a_Milestone_shows_in_the_projects_activity()
    {
        long id = await Templates.CreateAsync("Launch");
        await Templates.SaveAsync((Mona, id), tasks =>
        {
            tasks[0].Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId);
            tasks[1].Assignee = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId);
            tasks[2].IsMilestone = true;
        });

        await Templates.UseAsync(Mona, id);

        Assert.Equal((1, 1), (await Workspace.ToldAsync(Sami, NoticeKind.Assigned), await Workspace.ToldAsync(Cast.Dina, NoticeKind.Assigned)));
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal("Draft", (await db.ProjectActivities.SingleAsync(entry => entry.Kind == ProjectActivityKind.MilestoneMarked, Ct)).ToLabelOrName);
    }

    private protected override async Task PrepareAsync()
    {
        _air = await Templates.AddAirAsync();
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _air.Id, PersonId = Mona.Id, Role = TeamRole.Member }, Ct);
    }

    private Task<TaskDetail> ReadAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);
}
