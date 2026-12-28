using Hasana.Application.Forms;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whether the tasks a Form makes go to its own team's Intake, another team's or nobody, and who is told.</summary>
public sealed class FormTargetTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task A_form_starts_sending_to_its_own_teams_Intake_and_can_send_to_any_team_or_nobody()
    {
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        long id = await Forms.OpenAsync();

        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((FormTarget.OWN_INTAKE, null, Cast.ArtId), (form.Target, form.SectionId, form.Project.TeamId));
        Assert.Equal(["Art", "Film", "Studio"], form.Teams.Select(team => team.Name).Where(name => name is "Art" or "Film" or "Studio"));
        Assert.Equal("Art", await IntakeNameAsync());

        await Forms.ChangeAsync(id, content => content.Target = new FormTarget(film));
        Assert.Equal((new FormTarget(film), "Film"), (await TargetAsync(), await IntakeNameAsync()));

        await Forms.ChangeAsync(id, content => content.Target = FormTarget.NOBODY);
        Assert.Equal((FormTarget.NOBODY, null), (await TargetAsync(), await IntakeNameAsync()));

        await Forms.ChangeAsync(id, content => content.Target = new FormTarget(Cast.ArtId));
        Assert.Equal((FormTarget.OWN_INTAKE, "Art"), (await TargetAsync(), await IntakeNameAsync()));

        async Task<FormTarget> TargetAsync() => (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Target;

        async Task<string?> IntakeNameAsync() => Assert.Single((await Forms.Of(Cast.Mona).GetFormsAsync(Cast.ProjectId, Ct)).Forms).IntakeTeamName;
    }

    [Fact]
    public async Task A_team_that_does_not_exist_is_refused_and_the_form_keeps_everything_it_had()
    {
        long id = await Forms.OpenAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Forms.ChangeAsync(id, content =>
        {
            content.Name = "Posters";
            content.Target = new FormTarget(TestWorkspace.UNKNOWN_ID);
        }));

        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal(("Banner request", FormTarget.OWN_INTAKE), (form.Name, form.Target));
    }

    [Fact]
    public async Task A_task_sent_to_another_team_lands_in_its_Intake_and_its_lead_and_Dispatchers_alone_are_told()
    {
        (long film, TestWorkspace.Member lead) = await CreateFilmAsync();
        TestWorkspace.Member dispatcher = await Cast.Workspace.AddPersonToAsync("Rana Aziz", (film, TeamRole.Dispatcher));
        long id = await Forms.OpenAsync(content => content.Target = new FormTarget(film));

        long task = await Forms.SendAsync((Cast.Omar, id, "A trailer"));

        TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Film", null, null, "Omar Haddad"), (detail.AssigneeTeam!.Name, detail.Assignee, detail.SuggestedAssignee, detail.Requester!.Name));
        Assert.Equal([task], await IntakeAsync(lead, film));
        Assert.Empty(await IntakeAsync(Cast.Dina, Cast.ArtId));
        foreach (TestWorkspace.Member told in new[] { lead, dispatcher })
            Assert.Equal((1, 0), await ToldAsync(told));

        foreach (TestWorkspace.Member other in new[] { Cast.Sami, Cast.Dina, Cast.Lina, Cast.Omar })
            Assert.Equal((0, 0), await ToldAsync(other));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task A_Lead_only_team_and_one_without_claiming_take_the_task_under_their_own_rules(bool isLeadOnly, bool isClaimingAllowed)
    {
        (long film, TestWorkspace.Member lead) = await CreateFilmAsync();
        TestWorkspace.Member worker = await Cast.Workspace.AddPersonToAsync("Rana Aziz", (film, TeamRole.Member));
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = film, IsLeadOnly = isLeadOnly, IsClaimingAllowed = isClaimingAllowed }, Ct);
        long id = await Forms.OpenAsync(content => content.Target = new FormTarget(film));

        long task = await Forms.SendAsync((Cast.Omar, id, "A trailer"));

        Assert.Equal((1, 0), await ToldAsync(lead));
        Refusal? claimed = await TestWorkspace.OutcomeAsync(() => Intake(worker).ClaimAsync(task, Ct));
        Assert.Equal(isClaimingAllowed ? null : Refusal.ClaimNotAllowed, claimed);
        if (claimed is null)
            return;

        await lead.AssignAsync(task, worker.Id);
        Assert.Equal(worker.Id, (await lead.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task A_task_for_nobody_is_in_no_Intake_and_the_owning_teams_lead_and_Dispatchers_are_told_in_Activity()
    {
        long id = await Forms.OpenAsync(content => content.Target = FormTarget.NOBODY);

        long task = await Forms.SendAsync((Cast.Omar, id, "A banner"));

        TaskDetail detail = await Cast.Omar.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((null, null, null, "Omar Haddad", true), (detail.AssigneeTeam, detail.Assignee, detail.SuggestedAssignee, detail.Requester!.Name, detail.IsFollowing));
        Assert.Empty(await IntakeAsync(Cast.Dina, Cast.ArtId));
        foreach (TestWorkspace.Member told in new[] { Cast.Sami, Cast.Dina })
        {
            Assert.Equal((0, 1), await ToldAsync(told));
            IReadOnlyList<InboxItemView> items = await Cast.Workspace.Server.Api<IInboxService>(told.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
            Assert.Equal((task, "\u2068Omar Haddad\u2069 sent \u2068A banner\u2069 through a form, and nobody is assigned to it"),
                items.Where(item => item.Kind == NoticeKind.FormTaskUnassigned).Select(item => (item.TaskId!.Value, item.Text)).Single());
        }

        foreach (TestWorkspace.Member other in new[] { Cast.Lina, Cast.Mona, Cast.Omar })
            Assert.Equal((0, 0), await ToldAsync(other));
    }

    [Fact]
    public async Task Whoever_sends_a_task_for_nobody_is_not_told_of_it_themselves()
    {
        long id = await Forms.OpenAsync(content => content.Target = FormTarget.NOBODY);

        await Forms.SendAsync((Cast.Dina, id, "A banner"));

        Assert.Equal(((0, 1), (0, 0), (0, 0)), (await ToldAsync(Cast.Sami), await ToldAsync(Cast.Dina), await ToldAsync(Cast.Lina)));
    }

    [Fact]
    public async Task The_nearest_lead_above_is_told_when_the_owning_team_has_none()
    {
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Sami.Id, Ct);
        long id = await Forms.OpenAsync(content => content.Target = FormTarget.NOBODY);
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);

        await Forms.SendAsync((Cast.Omar, id, "A banner"));

        Assert.Equal(((0, 1), (0, 0), (0, 0)), (await ToldAsync(Cast.Lina), await ToldAsync(Cast.Sami), await ToldAsync(Cast.Dina)));
    }

    [Fact]
    public async Task A_lead_an_answer_mentions_is_told_of_a_task_for_nobody_only_once()
    {
        long id = await Forms.OpenAsync(content =>
        {
            content.Target = FormTarget.NOBODY;
            content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Who knows more?"));
        });

        await Forms.SendAsync((Cast.Omar, id, "A banner"), filling => filling.Answers[2].Text = $"[Sami]({new MentionLink(MentionKind.Person, Cast.Sami.Id).ToAddress()})");

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal(0, await Cast.Workspace.ToldAsync(Cast.Sami, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task The_nearest_lead_above_an_Intake_nobody_leads_is_told_once_of_a_forms_task_that_mentions_them()
    {
        long poster = await Cast.Workspace.CreateTeamAsync("Poster", Cast.ArtId);
        long id = await Forms.OpenAsync(content =>
        {
            content.Target = new FormTarget(poster);
            content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Who knows more?"));
        });

        await Forms.SendAsync((Cast.Omar, id, "A banner"), filling => filling.Answers[2].Text = $"[Sami]({new MentionLink(MentionKind.Person, Cast.Sami.Id).ToAddress()})");

        Assert.Equal(((1, 0), (0, 0), (0, 0)), (await ToldAsync(Cast.Sami), await ToldAsync(Cast.Dina), await ToldAsync(Cast.Lina)));
        Assert.Equal(0, await Cast.Workspace.ToldAsync(Cast.Sami, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task A_change_of_where_a_form_sends_is_a_line_of_its_own_in_Project_activity_and_others_may_not_make_it()
    {
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        long id = await Forms.OpenAsync();
        FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        content.Target = FormTarget.NOBODY;
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => Forms.Of(Cast.Mona).SaveFormAsync(content, Ct));

        await Forms.ChangeAsync(id, changed => changed.Target = new FormTarget(film));
        await Forms.ChangeAsync(id, changed => changed.Target = new FormTarget(film));
        await Forms.ChangeAsync(id, changed => (changed.Name, changed.Target) = ("Banners", FormTarget.NOBODY));
        await Forms.ChangeAsync(id, changed => changed.Target = FormTarget.OWN_INTAKE);

        IReadOnlyList<ProjectActivityView> activity = await Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser).GetActivityAsync(Cast.ProjectId, Ct);
        Assert.Equal(
            [("Banner request", "Film", "Dina Saleh"), ("Banners", null, "Dina Saleh"), ("Banners", "Art", "Dina Saleh")],
            activity.Reverse().Where(entry => entry.Kind == ProjectActivityKind.FormTargetChanged).Select(entry => (entry.FromLabelOrName, entry.ToLabelOrName, entry.Actor.Name)));
        Assert.Single(activity, entry => entry.Kind == ProjectActivityKind.FormChanged);
    }

    [Fact]
    public async Task Another_team_gets_the_task_of_a_private_project_and_nothing_else_of_it()
    {
        (long film, TestWorkspace.Member lead) = await CreateFilmAsync();
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long secret = await Cast.Mona.QuickAddAsync(hidden, "Merge teams");
        long section = await Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = hidden, Name = "Stealth" }, Ct);
        long id = await Forms.OpenAsync(content => (content.Target, content.SectionId) = (new FormTarget(film), section), hidden);

        long task = await Forms.SendAsync((Cast.Omar, id, "A trailer"));

        Assert.Equal([task], await IntakeAsync(lead, film));
        TaskDetail detail = await lead.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("A trailer", null), (detail.Name, detail.ProjectName));
        Assert.Empty(detail.Homes);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => lead.Tasks.GetTaskAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => lead.Projects.GetProjectAsync(new ProjectQuery { ProjectId = hidden }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Forms.Of(lead).GetFormsAsync(hidden, Ct));
        Assert.Equal("Stealth", Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Homes).SectionName);
    }

    private async Task<(long TeamId, TestWorkspace.Member Lead)> CreateFilmAsync()
    {
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        return (film, await Cast.Workspace.AddPersonToAsync("Huda Karim", (film, TeamRole.Lead)));
    }

    private IIntakeService Intake(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IIntakeService>(member.Browser);

    private async Task<IReadOnlyList<long>> IntakeAsync(TestWorkspace.Member member, long teamId) =>
        (await Intake(member).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct)).SelectMany(group => group.Tasks).Select(row => row.Id).ToList();

    /// <summary>How often <paramref name="member" /> was told that a task landed in an Intake, and that one is assigned to nobody.</summary>
    private async Task<(int Landed, int Unassigned)> ToldAsync(TestWorkspace.Member member) =>
        (await Cast.Workspace.ToldAsync(member, NoticeKind.LandedInIntake), await Cast.Workspace.ToldAsync(member, NoticeKind.FormTaskUnassigned));
}
