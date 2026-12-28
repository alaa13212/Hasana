using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Making tasks from the Task templates of Art's project on a Wednesday; Huda leads Air and Rami works in it.</summary>
public sealed class TaskFromTemplateTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    /// <summary>Two Working days after <see cref="TaskTemplateTestsBase.WEDNESDAY" />, past the weekend.</summary>
    private static readonly DateOnly SUNDAY = new(2026, 12, 20);

    private AirTeam _air = null!;

    [Fact]
    public async Task The_task_has_the_name_given_and_the_templates_description_and_subtasks_at_every_depth()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Description = "All **of** it" },
            Subtask("Write"),
            Subtask("Draft", form => (form.Depth, form.Description) = (2, "Short")),
            Subtask("Outline", form => form.Depth = 3),
            Subtask("Edit", form => form.Depth = 2),
            Subtask("Review"));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Equal(("Autumn launch", "All **of** it", Cast.ProjectId, (long?)null), (task.Name, task.Description, task.ProjectId, task.ParentId));
        Assert.Equal(["Write", "Review"], task.Subtasks.Select(subtask => subtask.Name));
        TaskDetail write = await ReadAsync(task.Subtasks[0].Id);
        Assert.Equal(["Draft", "Edit"], write.Subtasks.Select(subtask => subtask.Name));
        TaskDetail draft = await ReadAsync(write.Subtasks[0].Id);
        Assert.Equal(("Short", "Outline"), (draft.Description, Assert.Single(draft.Subtasks).Name));
    }

    [Fact]
    public async Task The_task_goes_last_in_the_section_it_was_started_from_and_else_in_none()
    {
        long section = await Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = Cast.ProjectId, Name = "Doing" }, Ct);
        await Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, SectionId = section, Name = "Earlier" });
        long id = await Templates.CreateAsync("Launch");

        await Templates.Of(Mona).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = "In doing", SectionId = section }, Ct);
        await Templates.UseAsync(Mona, id);

        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct);
        Assert.Equal([(null, "Autumn launch"), (section, "Earlier"), (section, "In doing")], project.Sections.SelectMany(listed => listed.Tasks.Select(task => (listed.Id, task.Name))));
    }

    [Fact]
    public async Task Dates_count_Working_days_from_the_day_of_use_which_is_day_nought()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", StartAfter = 0, DueAfter = 2 },
            Subtask("Today", form => form.DueAfter = 0),
            Subtask("Whenever"));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Equal((WEDNESDAY, SUNDAY, SUNDAY, 0), (task.StartDate, task.DueDate, task.OriginalDueDate, task.PushCount));
        Assert.Equal([(null, WEDNESDAY), (null, null)], task.Subtasks.Select(subtask => (subtask.StartDate, subtask.DueDate)));

        Cast.MoveTo(SUNDAY.AddDays(-1));
        Assert.Equal(SUNDAY.AddDays(-1), (await ReadAsync(await Templates.UseAsync(Mona, id))).StartDate);
    }

    [Fact]
    public async Task Each_task_goes_to_a_person_a_team_or_whoever_uses_the_template()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.USER },
            Subtask("Write", form => form.Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId)),
            Subtask("Sort out", form => (form.StartAfter, form.DueAfter, form.Assignee) = (0, 2, TemplateAssignee.Team(Cast.ArtId))),
            Subtask("Nobody"));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Cast.Dina, id));

        Assert.Equal((Cast.Dina.Id, Cast.ArtId), (task.Assignee?.Id, task.AssigneeTeam?.Id));
        TaskDetail write = await ReadAsync(task.Subtasks[0].Id);
        Assert.Equal((Sami.Id, Cast.ArtId, null), (write.Assignee?.Id, write.AssigneeTeam?.Id, write.Requester?.Id));
        TaskDetail sort = await ReadAsync(task.Subtasks[1].Id);
        Assert.Equal((null, Cast.ArtId, Cast.Dina.Id, SUNDAY, null), (sort.Assignee?.Id, sort.AssigneeTeam?.Id, sort.Requester?.Id, sort.DueDate, sort.StartDate));
        TaskDetail nobody = await ReadAsync(task.Subtasks[2].Id);
        Assert.Equal((null, null), (nobody.Assignee?.Id, nobody.AssigneeTeam?.Id));
    }

    [Fact]
    public async Task For_another_team_the_person_is_suggested_and_the_Due_date_becomes_the_Requested_date()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", StartAfter = 0, DueAfter = 2, Assignee = TemplateAssignee.Person(_air.Rami.Id, _air.Id) },
            Subtask("Team", form => (form.StartAfter, form.DueAfter, form.Assignee) = (1, 2, TemplateAssignee.Team(_air.Id))));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        AssertAsked(task, _air.Rami.Id);
        AssertAsked(await ReadAsync(task.Subtasks[0].Id), null);

        void AssertAsked(TaskDetail asked, long? suggested) =>
            Assert.Equal(
                (null, _air.Id, suggested, Mona.Id, SUNDAY, null, null, null),
                (asked.Assignee?.Id, asked.AssigneeTeam?.Id, asked.SuggestedAssignee?.Id, asked.Requester?.Id, asked.RequestedDate, asked.DueDate, asked.StartDate, asked.OriginalDueDate));
    }

    [Fact]
    public async Task A_named_person_the_user_may_not_assign_or_who_left_or_was_deactivated_leaves_the_task_in_the_teams_Intake()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", DueAfter = 2, Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) },
            Subtask("Left", form => form.Assignee = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId)),
            Subtask("Deactivated", form => form.Assignee = TemplateAssignee.Person(_air.Rami.Id, _air.Id)),
            Subtask("Mine", form => form.Assignee = TemplateAssignee.USER));
        await Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _air.Id, PersonId = Cast.Dina.Id, Role = TeamRole.Member }, Ct);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(_air.Rami.Id, Ct);
        await Workspace.MakeLeadOnlyAsync(Cast.ArtId);

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Equal((null, Cast.ArtId, Sami.Id, SUNDAY), (task.Assignee?.Id, task.AssigneeTeam?.Id, task.SuggestedAssignee?.Id, task.DueDate));
        List<TaskDetail> subtasks = new();
        foreach (TaskRow subtask in task.Subtasks)
            subtasks.Add(await ReadAsync(subtask.Id));

        Assert.Equal(
            [(null, Cast.ArtId, null), (null, _air.Id, null), (null, Cast.ArtId, Mona.Id)],
            subtasks.Select(subtask => (subtask.Assignee?.Id, subtask.AssigneeTeam?.Id, subtask.SuggestedAssignee?.Id)));
    }

    [Fact]
    public async Task A_lead_above_assigns_as_they_would_by_hand_and_does_their_own_task_for_the_team_they_are_in()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", DueAfter = 2, Assignee = TemplateAssignee.Person(Mona.Id, Cast.ArtId) },
            Subtask("Mine", form => (form.DueAfter, form.Assignee) = (2, TemplateAssignee.USER)));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Cast.Lina, id));

        Assert.Equal((Mona.Id, SUNDAY), (task.Assignee?.Id, task.DueDate));
        TaskDetail own = await ReadAsync(task.Subtasks[0].Id);
        Assert.Equal((Cast.Lina.Id, Cast.StudioId, SUNDAY, null), (own.Assignee?.Id, own.AssigneeTeam?.Id, own.RequestedDate, own.DueDate));
    }

    [Fact]
    public async Task The_new_task_tells_whoever_it_goes_to_and_whoever_it_mentions_once_a_task_and_its_user_nothing()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Description = $"{Mentioning(Sami)} {Mentioning(Cast.Omar)} {Mentioning(Mona)}", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) },
            Subtask("Ask Air", form => (form.Description, form.Assignee) = ($"{Mentioning(_air.Huda)} {Mentioning(Cast.Omar)}", TemplateAssignee.Team(_air.Id))),
            Subtask("Mine", form => form.Assignee = TemplateAssignee.USER));

        long task = await Templates.UseAsync(Mona, id);

        Assert.Equal((1, 0), (await Workspace.ToldAsync(Sami, NoticeKind.Assigned), await Workspace.ToldAsync(Sami, NoticeKind.MentionedYou)));
        Assert.Equal((1, 0), (await Workspace.ToldAsync(_air.Huda, NoticeKind.LandedInIntake), await Workspace.ToldAsync(_air.Huda, NoticeKind.MentionedYou)));
        Assert.Equal(2, await Workspace.ToldAsync(Cast.Omar, NoticeKind.MentionedYou));
        Assert.Equal((0, 0), (await Workspace.ToldAsync(Mona, NoticeKind.Assigned), await Workspace.ToldAsync(Mona, NoticeKind.MentionedYou)));
        Assert.Superset(new HashSet<long> { Sami.Id, Cast.Omar.Id }, (await ReadAsync(task)).Followers.Select(follower => follower.Id).ToHashSet());
    }

    [Fact]
    public async Task A_task_the_description_mentions_is_related_to_the_new_one()
    {
        long brief = await Mona.QuickAddAsync(Cast.ProjectId, "The brief");
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch" },
            Subtask("Read", form => form.Description = $"[it]({new MentionLink(MentionKind.Task, brief).ToAddress()})"));

        TaskDetail task = await ReadAsync(await Templates.UseAsync(Mona, id));

        Assert.Contains((await ReadAsync(task.Subtasks[0].Id)).RelatedTasks!.Items, related => related.Id == brief);
        foreach (long related in new[] { brief, task.Subtasks[0].Id })
            Assert.Single(await Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(related, Ct), entry => entry.Kind == ActivityKind.RelatedTaskAdded);
    }

    [Fact]
    public async Task History_shows_the_task_as_made_by_hand_and_never_names_the_template()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", DueAfter = 2, Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) },
            Subtask("Write"));

        long task = await Templates.UseAsync(Mona, id);

        IReadOnlyList<ActivityView> history = await Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(task, Ct);
        Assert.Equal([(ActivityKind.Created, null), (ActivityKind.SubtaskAdded, "Write"), (ActivityKind.Assigned, null)], history.Reverse().Select(entry => (entry.Kind, entry.To)));
        Assert.All(history, entry => Assert.Equal("Mona Al-Saud", entry.Actor.Name));
    }

    [Fact]
    public async Task Changing_or_deleting_the_template_changes_no_task_made_from_it()
    {
        long id = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Description = "First" }, Subtask("Write"));
        long task = await Templates.UseAsync(Mona, id);
        TaskTemplateForm form = await Templates.FormAsync(Mona, id);
        form.Tasks = [new TemplateTaskForm { Name = "Other", Description = "Second" }];

        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);
        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);

        TaskDetail made = await ReadAsync(task);
        Assert.Equal(("Autumn launch", "First", "Write"), (made.Name, made.Description, Assert.Single(made.Subtasks).Name));
    }

    [Fact]
    public async Task When_the_task_cannot_be_made_nothing_is_and_the_reason_is_given()
    {
        long id = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) }, Subtask("Write"));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Templates.Of(Mona).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = "Autumn", SectionId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => Templates.Of(Mona).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => Templates.UseAsync(Mona, TestWorkspace.UNKNOWN_ID));

        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct);
        Assert.Empty(project.Sections.SelectMany(section => section.Tasks));
        Assert.Equal(0, await Workspace.ToldAsync(Sami, NoticeKind.Assigned));
    }

    private protected override async Task PrepareAsync() => _air = await Templates.AddAirAsync();

    private static TemplateTaskForm Subtask(string name, Action<TemplateTaskForm>? change = null)
    {
        TemplateTaskForm form = new() { Name = name, Depth = 1 };
        change?.Invoke(form);
        return form;
    }

    private static string Mentioning(TestWorkspace.Member member) => $"[them]({new MentionLink(MentionKind.Person, member.Id).ToAddress()})";

    private Task<TaskDetail> ReadAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);
}
