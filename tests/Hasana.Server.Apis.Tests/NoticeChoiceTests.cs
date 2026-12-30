using System.Text.Json.Nodes;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class NoticeChoiceTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    public static readonly TheoryData<NoticeTopic> TOPICS = new(Enum.GetValues<NoticeTopic>());

    [Fact]
    public async Task All_is_sent_at_first_but_the_rest_of_Activity()
    {
        Assert.Equal(
            [
                new NoticeChoiceView(NoticeTopic.AssignedToMe, true, null),
                new NoticeChoiceView(NoticeTopic.TeamIntake, true, null),
                new NoticeChoiceView(NoticeTopic.ReviewsForMe, true, null),
                new NoticeChoiceView(NoticeTopic.WaitingOnOthers, true, null),
                new NoticeChoiceView(NoticeTopic.Mentions, true, null),
                new NoticeChoiceView(NoticeTopic.Comments, true, null),
                new NoticeChoiceView(NoticeTopic.RestOfActivity, false, null),
            ],
            await HudaChoices.GetAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(TOPICS))]
    public async Task A_topic_alone_on_sends_its_notices_and_alone_off_sends_none_of_them(NoticeTopic topic)
    {
        await ChooseOnlyAsync(topic, isOn: true);
        await HappenAsync(topic);
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(Phone));

        await ChooseOnlyAsync(topic, isOn: false);
        TestWorkspace.Member sara = await Workspace.AddPersonToAsync("Sara Nasser", (ArtId, TeamRole.Member));
        long task = await sara.QuickAddAsync(await sara.CreateProjectAsync("Autumn release", ArtId), "Ink the hero");
        await HappenAsync(topic, task);
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(Phone));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task The_choice_that_counts_is_the_one_when_the_notice_is_sent(bool isOnInTheEnd, int sent)
    {
        await ChooseAsync(NoticeTopic.AssignedToMe, !isOnInTheEnd);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await ChooseAsync(NoticeTopic.AssignedToMe, isOnInTheEnd);

        await PassAsync(MINUTE);
        await ChooseAsync(NoticeTopic.AssignedToMe, true);
        await PassAsync(MINUTE);

        Assert.Equal(sent, Service.MessagesOf(Phone).Count);
    }

    [Fact]
    public async Task Choices_are_each_persons_own_and_recorded_nowhere()
    {
        await ChooseAsync(NoticeTopic.Mentions, false);

        Assert.True((await Workspace.Server.Api<INoticeChoiceService>(Workspace.Admin.Browser).GetAsync(Ct)).Single(choice => choice.Topic == NoticeTopic.Mentions).IsPushOn);
        Assert.Empty(await Workspace.Server.Api<IOrganisationSettingsService>(Workspace.Admin.Browser).GetChangesAsync(Ct));
    }

    [Fact]
    public async Task Choices_outlive_a_deactivation_while_devices_do_not()
    {
        await ChooseAsync(NoticeTopic.Mentions, false);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Huda.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, (DateTimeOffset?)null), Ct);

        TestWorkspace.Member returned = Huda with { Browser = Workspace.Server.CreateSessionBrowser(Huda.Id) };

        Assert.False((await Workspace.Server.Api<INoticeChoiceService>(returned.Browser).GetAsync(Ct)).Single(choice => choice.Topic == NoticeTopic.Mentions).IsPushOn);
        Assert.Empty((await PushOf(returned).GetAsync(Ct)).Devices);
    }

    [Fact]
    public Task A_topic_Hasana_does_not_know_is_refused() =>
        TestWorkspace.AssertRefusedAsync(Refusal.UnknownNoticeTopic, () => ChooseAsync((NoticeTopic)99, true));

    [Fact]
    public async Task Push_off_for_everyone_drops_what_waits_and_keeps_devices_and_choices_and_on_again_sends_only_new_notices()
    {
        await ChooseAsync(NoticeTopic.ReviewsForMe, false);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await ChangeSettingsAsync(form => form.IsPushOn = false);
        await MentionHudaAsync("while off");

        PushSetup off = await PushOf(Huda).GetAsync(Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.PushTurnedOff, () => PushOf(Huda).TurnOnAsync(Phone.Form, Ct));
        await PassAsync(MINUTE);
        await ChangeSettingsAsync(form => form.IsPushOn = true);
        await PassAsync(MINUTE);
        Assert.Equal(0, Service.Asked);
        await MentionHudaAsync("on again");
        await PassAsync(MINUTE);

        Assert.True(off.IsOffForEveryone);
        Assert.Single(off.Devices);
        Assert.False((await PushOf(Huda).GetAsync(Ct)).IsOffForEveryone);
        Assert.False((await HudaChoices.GetAsync(Ct)).Single(choice => choice.Topic == NoticeTopic.ReviewsForMe).IsPushOn);
        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.StartsWith("on again", Of(message, "body"), StringComparison.Ordinal);
    }

    /// <summary>Sets <paramref name="topic" /> to <paramref name="isOn" /> and every other to the opposite.</summary>
    private async Task ChooseOnlyAsync(NoticeTopic topic, bool isOn)
    {
        foreach (NoticeTopic each in Enum.GetValues<NoticeTopic>())
            await ChooseAsync(each, each == topic ? isOn : !isOn);
    }

    /// <summary>Has something of <paramref name="topic" /> happen to Huda, on the task with <paramref name="taskId" /> or the first one.</summary>
    private async Task HappenAsync(NoticeTopic topic, long? taskId = null)
    {
        long task = taskId ?? TaskId;
        switch (topic)
        {
            case NoticeTopic.AssignedToMe:
                await Mona.AssignAsync(task, Huda.Id);
                break;
            case NoticeTopic.TeamIntake:
                long studio = await Workspace.CreateTeamAsync($"Studio {task}");
                await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
                await Mona.AssignTeamAsync(task, studio);
                break;
            case NoticeTopic.ReviewsForMe:
                await Mona.AssignAsync(task, Mona.Id);
                await Mona.RequestApprovalAsync(task, Huda);
                break;
            case NoticeTopic.WaitingOnOthers:
                await Huda.AssignAsync(task, Huda.Id);
                await Huda.RequestApprovalAsync(task, Mona);
                await Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await Mona.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);
                break;
            case NoticeTopic.Mentions:
                await MentionHudaAsync("see", task);
                break;
            case NoticeTopic.Comments:
                await Workspace.Server.Api<IFollowerService>(Huda.Browser).FollowTaskAsync(task, Ct);
                await MonaComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Darker" }, Ct);
                break;
            default:
                long project = await Mona.CreateProjectAsync($"Project {task}", ArtId);
                await Mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = project, PersonId = Huda.Id }, Ct);
                break;
        }
    }
}
