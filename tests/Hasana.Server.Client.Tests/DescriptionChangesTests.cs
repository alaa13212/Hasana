using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class DescriptionChangesTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long REVISION = 55;

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private static readonly ActivityView CHANGE = new(MONA, DefaultServerAnswers.POSTED.AddHours(2), ActivityKind.DescriptionChanged, null, null, null, RevisionId: REVISION);

    private static readonly DescriptionDiff DIFF = new(
    [
        new DiffLine([new DiffPart(DiffKind.Same, "راجع التصميم مع "), new DiffPart(DiffKind.Same, "سارة علي"), new DiffPart(DiffKind.Same, " قبل "), new DiffPart(DiffKind.Removed, "الخميس"), new DiffPart(DiffKind.Added, "الأحد")]),
        new DiffLine([], 4),
        new DiffLine([new DiffPart(DiffKind.Added, "Plan: "), new DiffPart(DiffKind.Added, "hero.png"), new DiffPart(DiffKind.Added, " and "), new DiffPart(DiffKind.Added, string.Empty, MentionKind.Task), new DiffPart(DiffKind.Added, string.Empty, MentionKind.Attachment)]),
        new DiffLine([new DiffPart(DiffKind.Removed, "**Old** heading")]),
        new DiffLine([]),
    ]);

    public DescriptionChangesTests()
    {
        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default), [CHANGE, .. DefaultServerAnswers.ACTIVITY]);
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, default), DIFF);
    }

    [Theory]
    [InlineData("en", "View changes", "Description changes", "Unchanged lines: 4", "Private task", "Private attachment", "Close")]
    [InlineData("ar", "عرض التغييرات", "تغييرات الوصف", "أسطر دون تغيير: 4", "مهمة خاصة", "مرفق خاص", "إغلاق")]
    public void A_description_change_opens_its_diff_with_added_and_removed_text_collapsed_lines_and_private_items_in_the_interface_language(
        string code, string view, string title, string unchanged, string privateTask, string privateAttachment, string close)
    {
        UseLanguage(code);
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        IElement button = feed.Find($"#description-changes-{REVISION}");
        button.Click();

        Assert.Equal(view, button.TextContent);
        Assert.Equal(REVISION, Assert.Single(Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, default))));
        IElement dialog = feed.Find($"#description-changes-{REVISION}-dialog");
        Assert.Equal(title, dialog.QuerySelector("h2")!.TextContent);
        Assert.Equal(close, dialog.QuerySelector(".modal-action button")!.TextContent);
        IElement diff = dialog.QuerySelector(".description-diff")!;
        IElement[] lines = diff.Children.ToArray();
        Assert.Equal(["الخميس"], lines[0].QuerySelectorAll("del").Select(removed => removed.TextContent));
        Assert.Equal(["الأحد"], lines[0].QuerySelectorAll("ins").Select(added => added.TextContent));
        Assert.Equal("auto", lines[0].GetAttribute("dir"));
        Assert.Equal(unchanged, lines[1].TextContent);
        Assert.Contains("diff-hidden", lines[1].ClassList);
        Assert.Equal($"Plan: hero.png and {privateTask}{privateAttachment}", lines[2].TextContent);
        Assert.Equal([privateTask, privateAttachment], lines[2].QuerySelectorAll("ins.mention-private").Select(item => item.TextContent));
        Assert.Equal("**Old** heading", lines[3].QuerySelector("del")!.TextContent);
        Assert.Empty(lines[4].QuerySelectorAll("ins, del, span"));
        Assert.Equal(5, lines.Length);
    }

    [Fact]
    public void Words_come_from_the_diff_as_text_never_as_markup()
    {
        UseLanguage("en");
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, default),
            new DescriptionDiff([new DiffLine([new DiffPart(DiffKind.Added, "<b onclick=x>bold</b> <script>x</script>")])]));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        IElement added = feed.Find(".description-diff ins");
        Assert.Equal("<b onclick=x>bold</b> <script>x</script>", added.TextContent);
        Assert.Empty(added.Children);
    }

    [Fact]
    public void The_dialog_names_who_changed_the_description_and_when()
    {
        UseLanguage("en");
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        IElement header = feed.Find($"#description-changes-{REVISION}-dialog p.text-muted");
        Assert.Equal(["Mona Al-Saud"], header.QuerySelectorAll("bdi").Select(name => name.TextContent));
        Assert.Contains("changed the description", header.TextContent, StringComparison.Ordinal);
        Assert.NotNull(header.QuerySelector("time"));
    }

    [Fact]
    public void An_earlier_entry_with_no_stored_snapshot_has_no_button_and_still_reads_cleanly()
    {
        UseLanguage("en");
        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default), DefaultServerAnswers.ACTIVITY);

        IRenderedComponent<TaskFeed> feed = ShowActivity();

        Assert.Contains("changed the description", feed.Markup, StringComparison.Ordinal);
        Assert.Empty(feed.FindAll("[id^=description-changes]"));
        Assert.Empty(feed.FindAll("dialog.modal h2"));
    }

    [Fact]
    public void Only_a_description_change_shows_the_button_and_the_comments_feed_leaves_description_changes_out()
    {
        UseLanguage("en");
        IRenderedComponent<TaskFeed> comments = Render<TaskFeed>(parameters => parameters.Add(component => component.TaskId, TASK));
        Assert.Empty(comments.FindAll("[id^=description-changes]"));

        comments.Find("#feed-mode-All").Change("on");

        Assert.Single(comments.FindAll("button[id^=description-changes]"));
    }

    [Fact]
    public void A_diff_the_server_refuses_shows_the_refusal_in_the_dialog_and_no_diff()
    {
        UseLanguage("en");
        Server.Refuse<ITaskActivityService>(service => service.GetDescriptionChangesAsync(0, default), Refusal.UnknownTask);
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        IElement dialog = feed.Find($"#description-changes-{REVISION}-dialog");
        Assert.Contains("This task no longer exists.", dialog.TextContent, StringComparison.Ordinal);
        Assert.Empty(dialog.QuerySelectorAll(".description-diff"));
    }

    [Fact]
    public void The_dialog_says_it_is_loading_until_the_diff_arrives_and_asks_again_each_time_it_opens()
    {
        UseLanguage("en");
        TaskCompletionSource<DescriptionDiff> held = Server.HoldNext<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, default));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();
        Assert.Equal("Loading…", feed.Find($"#description-changes-{REVISION}-dialog p:not(.text-muted)").TextContent);
        held.SetResult(DIFF);
        feed.WaitForAssertion(() => Assert.NotEmpty(feed.FindAll(".description-diff")));

        feed.Find($"#description-changes-{REVISION}").Click();

        Assert.Equal(2, Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, default)).Count);
    }

    [Theory]
    [InlineData("en", "View changes")]
    [InlineData("ar", "عرض التغييرات")]
    public void Agent_activity_opens_the_diff_of_a_description_an_agent_saved(string code, string view)
    {
        UseLanguage(code);
        Server.Answer<ITaskActivityService, IReadOnlyList<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            [new AgentActionView(21, "Set up the rig", 3, new PersonSummary(7, "Sara[bot]", "sara@alnoor.example"), DefaultServerAnswers.CONNECTED, CHANGE with { Actor = new PersonSummary(7, "Sara[bot]", "sara@alnoor.example") })]);

        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();
        IElement button = page.Find($"#description-changes-{REVISION}");
        button.Click();

        Assert.Equal(view, button.TextContent);
        Assert.NotEmpty(page.FindAll(".description-diff"));
    }

    [Fact]
    public void An_agent_action_that_is_not_a_description_change_has_no_button()
    {
        UseLanguage("en");
        Server.Answer<ITaskActivityService, IReadOnlyList<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            [new AgentActionView(21, "Set up the rig", 3, MONA, DefaultServerAnswers.CONNECTED, DefaultServerAnswers.ACTIVITY[^1])]);

        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();

        Assert.Empty(page.FindAll("[id^=description-changes]"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_diff_dialog_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();

        AssertFitsAPhone(feed);
    }

    private IRenderedComponent<TaskFeed> ShowActivity()
    {
        IRenderedComponent<TaskFeed> feed = Render<TaskFeed>(parameters => parameters.Add(component => component.TaskId, TASK));
        feed.Find("#feed-mode-All").Change("on");
        return feed;
    }
}
