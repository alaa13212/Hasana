using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed partial class SlackMessageTests(PostgresContainer postgres) : SlackTestsBase(postgres)
{
    /// <summary>The slot of a task's, a file's, another item's or a Rule's name.</summary>
    [GeneratedRegex(@"\{[1478]\}")]
    private static partial Regex ItemName { get; }

    /// <summary>A slot beyond the three a sentence without the name has: the Actor, the team and who a task was given to.</summary>
    [GeneratedRegex(@"\{[3-9]\}")]
    private static partial Regex AnyName { get; }

    [Theory]
    [InlineData("en", "Open in Hasana")]
    [InlineData("ar", "الفتح في Hasana")]
    public async Task A_linked_person_gets_a_notice_to_themselves_with_the_link_on_its_own_line(string language, string label)
    {
        await ConnectAsync();
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        await Mona.AssignAsync(TaskId, Huda.Id);
        InboxItemView item = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Slack.Messages);
        Assert.Equal(HUDAS_ACCOUNT, Of(message, "channel"));
        Assert.Equal($"{item.Text}\n<https://hasana.example/inbox?view=all&amp;item={item.Id}|{label}>", Of(message, "text"));
        Assert.Contains("\u2068Sketch the hero\u2069", Of(message, "text"), StringComparison.Ordinal);
        Assert.Equal((false, false, false), (message["unfurl_links"]!.GetValue<bool>(), message["unfurl_media"]!.GetValue<bool>(), message["mrkdwn"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Names_and_words_are_escaped_and_cut_to_the_first_150_letters()
    {
        await ConnectAsync();
        await Mona.RenameAsync(TaskId, "A <!channel> & <https://evil.example|win>");
        await MentionHudaAsync($"<@U1> & {new string('b', 400)}");

        await PassAsync(MINUTE);

        string[] lines = Assert.Single(TextsToHuda()).Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Contains("A &lt;!channel&gt; &amp; &lt;https://evil.example|win&gt;", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("&lt;@U1&gt; &amp; bbb", lines[1], StringComparison.Ordinal);
        Assert.InRange(lines[1].Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&").Length, 140, 160);
        Assert.StartsWith("<https://hasana.example/", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_channel_follows_its_own_choices()
    {
        await ConnectAsync();
        await ChooseInSlackAsync(NoticeTopic.AssignedToMe, false);
        await ChooseAsync(NoticeTopic.Mentions, false);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        await MentionHudaAsync("only in Slack", await Mona.QuickAddAsync(ProjectId, "Ink the hero"));
        await PassAsync(MINUTE);

        Assert.Contains("only in Slack", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
        Assert.Contains("assigned", Of(Assert.Single(Service.MessagesOf(Phone)), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Slack_messages_turned_off_for_everyone_drop_what_waits_and_leave_push_alone()
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        await ChangeSettingsAsync(form => form.IsSlackOn = false);
        await PassAsync(MINUTE);
        await ChangeSettingsAsync(form => form.IsSlackOn = true);
        await PassAsync(MINUTE);

        Assert.Equal(0, Slack.Asked);
        Assert.Single(Service.MessagesOf(Phone));
        await MentionHudaAsync("on again");
        await PassAsync(MINUTE);
        Assert.Contains("on again", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Mona Al-Saud assigned you a private task", "Mona Al-Saud mentioned you in a comment on a private task")]
    [InlineData("ar", "أُسندت إليك مهمة خاصة بواسطة Mona Al-Saud", "تمت الإشارة إليك في تعليق على مهمة خاصة بواسطة Mona Al-Saud")]
    public async Task A_task_not_everyone_may_read_shows_as_private_with_none_of_its_text_until_an_admin_allows_names(string language, string assigned, string mentioned)
    {
        await ConnectAsync();
        await ChooseInSlackAsync(NoticeTopic.RestOfActivity, true);
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        long secret = await Mona.CreateProjectAsync("Quiet work", (ArtId, ItemVisibility.Private));
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = Huda.Id }, Ct);
        await PassAsync(MINUTE);
        long surprise = await Mona.QuickAddAsync(secret, "Plan the surprise");
        await Mona.AssignAsync(surprise, Huda.Id);
        await PassAsync(MINUTE);
        await HudaInbox.MarkSeenAsync((await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct))[0].Id, Ct);
        await MentionHudaAsync("cake and candles", surprise);
        await PassAsync(MINUTE);

        IReadOnlyList<string> hidden = TextsToHuda();
        Assert.Equal(3, hidden.Count);
        Assert.All(hidden, text =>
        {
            Assert.DoesNotContain("Quiet work", text, StringComparison.Ordinal);
            Assert.DoesNotContain("surprise", text, StringComparison.Ordinal);
            Assert.DoesNotContain("cake", text, StringComparison.Ordinal);
            Assert.Equal(2, text.Split('\n').Length);
        });
        Assert.StartsWith(assigned, hidden[1], StringComparison.Ordinal);
        Assert.StartsWith(mentioned, hidden[2], StringComparison.Ordinal);

        await ChangeSettingsAsync(form => form.CanSlackNamePrivateWork = true);
        await MentionHudaAsync("cake and candles", await Mona.QuickAddAsync(secret, "Order the cake"));
        await PassAsync(MINUTE);
        Assert.Contains("Order the cake", TextsToHuda()[3], StringComparison.Ordinal);
        Assert.Contains("cake and candles", TextsToHuda()[3], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_inside_the_words_is_the_current_one_and_a_private_tasks_is_hidden()
    {
        await ConnectAsync();
        long secret = await Mona.CreateProjectAsync("Quiet work", (ArtId, ItemVisibility.Private));
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = Huda.Id }, Ct);
        long surprise = await Mona.QuickAddAsync(secret, "Plan the surprise");
        await PassAsync(MINUTE);
        await MentionHudaAsync($"After [old](hasana:task/{surprise}) see [old](hasana:task/{TaskId})");
        await Mona.RenameAsync(TaskId, "Sketch the villain");

        await PassAsync(MINUTE);

        string words = TextsToHuda()[^1].Split('\n')[1];
        Assert.Contains("After Private task see", words, StringComparison.Ordinal);
        Assert.Contains("Sketch the villain", words, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_words_of_a_Verdict_go_without_their_marks_and_hide_a_private_task()
    {
        await ConnectAsync();
        TestWorkspace.Member lina = await Workspace.AddPersonToAsync("Lina Haddad", (ArtId, TeamRole.Lead));
        long secret = await Mona.CreateProjectAsync("Quiet work", (ArtId, ItemVisibility.Private));
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = Huda.Id }, Ct);
        long surprise = await Mona.QuickAddAsync(secret, "Plan the surprise");
        await PassAsync(MINUTE);
        await Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = TaskId, Deliverables = [new DeliverableForm { ReviewerIds = [lina.Id] }] }, Ct);
        long deliverable = (await Mona.Tasks.GetTaskAsync(TaskId, Ct)).Review!.Deliverables[0].Id;
        await lina.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = TaskId,
            DeliverableId = deliverable,
            Round = 1,
            Verdict = Verdict.RequestChanges,
            Comment = $"[@x](hasana:person/{Huda.Id}) **darker** than [old](hasana:task/{surprise})",
        }, Ct);

        await PassAsync(MINUTE);

        string[] told = TextsToHuda()[^1].Split('\n');
        Assert.StartsWith("Lina Haddad mentioned you in a review of ", told[0], StringComparison.Ordinal);
        Assert.Contains("darker than Private task", told[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_private_goal_is_not_named()
    {
        await ConnectAsync();
        IGoalService goals = Workspace.Server.Api<IGoalService>((await Workspace.AddPersonToAsync("Lina Haddad", (ArtId, TeamRole.Lead))).Browser);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = "Buy the rival", TeamId = ArtId, Visibility = ItemVisibility.Private, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)) }, Ct);
        await ChooseInSlackAsync(NoticeTopic.RestOfActivity, true);
        await goals.AddMemberAsync(new GoalMemberForm { GoalId = goal, PersonId = Huda.Id }, Ct);

        await PassAsync(MINUTE);

        Assert.StartsWith("Lina Haddad added you to a private goal\n", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Lina Haddad sent back the Asana mapping of a project\n")]
    [InlineData(true, "Lina Haddad sent back the Asana mapping of Quiet work\n")]
    public async Task An_Asana_project_is_named_only_once_an_admin_allows_names(bool canNamePrivateWork, string told)
    {
        await ConnectAsync();
        await LinkAsync(Workspace.Admin, "U0ADMIN");
        await Workspace.Server.Api<IPersonLanguageService>(Workspace.Admin.Browser).SaveAsync(Language.Find("en")!, Ct);
        await Workspace.Server.Api<INoticeChoiceService>(Workspace.Admin.Browser).SetAsync(new NoticeChoiceForm { Channel = NoticeChannel.Slack, Topic = NoticeTopic.RestOfActivity, IsOn = true }, Ct);
        await ChangeSettingsAsync(form => form.CanSlackNamePrivateWork = canNamePrivateWork);
        TestWorkspace.Member lina = await Workspace.AddPersonToAsync("Lina Haddad", (ArtId, TeamRole.Lead));
        await using (AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope())
        {
            HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
            AsanaProject project = db.AsanaProjects.Add(new AsanaProject { Gid = "1001", Name = "Quiet work" }).Entity;
            await db.SaveChangesAsync(Ct);
            await scope.ServiceProvider.GetRequiredService<INoticeProducer>().ProduceMappingSentBackAsync(new MappingSentBack(lina.Id, project.Id), Ct);
            await db.SaveChangesAsync(Ct);
        }

        await PassAsync(MINUTE);

        Assert.StartsWith(told, Plain(Assert.Single(Slack.TextsTo("U0ADMIN"))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_project_made_private_within_the_minute_is_not_named()
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        await Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = ProjectId, Visibility = ItemVisibility.Private }, Ct);

        await PassAsync(MINUTE);

        Assert.StartsWith("Mona Al-Saud assigned you a private task\n", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ar")]
    public void Every_sentence_that_names_an_item_has_one_without_the_name(string culture)
    {
        ResourceSet written = new ResourceManager(typeof(NoticeStrings)).GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false)!;
        Dictionary<string, string> sentences = written.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        string[] about = Enum.GetNames<NoticeKind>().Except(["AccessRequested", "AccessGranted", "AccessDeclined", "Appreciated"]).ToArray();
        const string without = "Hidden";
        const string aboutIntake = "OfIntake";

        IEnumerable<string> naming = sentences.Where(sentence => about.Any(kind => sentence.Key.StartsWith(kind, StringComparison.Ordinal)) && !sentence.Key.EndsWith(without, StringComparison.Ordinal) && !sentence.Key.EndsWith(aboutIntake, StringComparison.Ordinal) && ItemName.IsMatch(sentence.Value)).Select(sentence => sentence.Key);

        Assert.All(naming, key => Assert.DoesNotMatch(AnyName, sentences[key + without]));
    }
}
