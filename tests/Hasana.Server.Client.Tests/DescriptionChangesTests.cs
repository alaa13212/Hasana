using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class DescriptionChangesTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long REVISION = 55;

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private static readonly PersonSummary HUDA = new(9, "Huda Nasser", "huda@alnoor.example");

    private static readonly ActivityView CHANGE = new(MONA.AsActor(), DefaultServerAnswers.POSTED.AddHours(2), ActivityKind.DescriptionChanged, null, null, null, RevisionId: REVISION);

    private static readonly DescriptionDiff DIFF = new(
    [
        new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Same, "راجع التصميم مع "), new DiffPart(DiffKind.Same, "سارة علي", IsName: true), new DiffPart(DiffKind.Same, " قبل "), new DiffPart(DiffKind.Removed, "الخميس"), new DiffPart(DiffKind.Added, "الأحد")]),
        new DiffLine(DiffKind.Same, [], [Same("One"), Same("Two"), Same("Three"), Same("Four")]),
        new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "Plan: "), new DiffPart(DiffKind.Added, "hero.png", IsName: true), new DiffPart(DiffKind.Added, " and "), new DiffPart(DiffKind.Added, string.Empty, MentionKind.Task), new DiffPart(DiffKind.Added, string.Empty, MentionKind.Attachment)]),
        new DiffLine(DiffKind.Removed, [new DiffPart(DiffKind.Removed, "**Old** heading")]),
        new DiffLine(DiffKind.Added, []),
        new DiffLine(DiffKind.Removed, []),
        new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Same, "Front"), new DiffPart(DiffKind.Removed, "\n"), new DiffPart(DiffKind.Added, " "), new DiffPart(DiffKind.Same, "side")]),
    ]);

    public DescriptionChangesTests()
    {
        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default), [CHANGE, .. DefaultServerAnswers.ACTIVITY]);
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default), DIFF);
    }

    [Theory]
    [InlineData("en", "View changes", "Description changes", "Unchanged lines: 4", "Private task", "Private attachment", "Close", "Added blank line", "Removed blank line", "Removed line break")]
    [InlineData("ar", "عرض التغييرات", "تغييرات الوصف", "أسطر دون تغيير: 4", "مهمة خاصة", "مرفق خاص", "إغلاق", "سطر فارغ مضاف", "سطر فارغ محذوف", "فاصل سطر محذوف")]
    public void A_description_change_opens_its_diff_with_added_and_removed_text_folded_lines_and_private_items_in_the_interface_language(
        string code, string view, string title, string unchanged, string privateTask, string privateAttachment, string close, string addedBlank, string removedBlank, string removedBreak)
    {
        UseLanguage(code);
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        IElement button = feed.Find($"#description-changes-{REVISION}");
        button.Click();

        Assert.Equal(view, button.TextContent);
        Assert.Equal((TASK, REVISION), (Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, 0, default)).Single(), Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, 0, default), 1).Single()));
        IElement dialog = feed.Find($"#description-changes-{REVISION}-dialog");
        Assert.Equal(title, dialog.QuerySelector("h2")!.TextContent);
        Assert.Equal(close, dialog.QuerySelector(".dialog-close")!.GetAttribute("aria-label"));
        IElement[] lines = dialog.QuerySelector(".description-diff")!.Children.ToArray();
        Assert.Equal(["الخميس"], lines[0].QuerySelectorAll("del").Select(removed => removed.TextContent));
        Assert.Equal(["الأحد"], lines[0].QuerySelectorAll("ins").Select(added => added.TextContent));
        Assert.Equal("auto", lines[0].GetAttribute("dir"));
        Assert.Equal("auto", lines[0].QuerySelectorAll("span")[1].GetAttribute("dir"));
        Assert.Equal(unchanged, lines[1].TextContent.Trim());
        Assert.Contains("diff-hidden", lines[1].ClassList);
        Assert.Equal($"Plan: hero.png and {privateTask}{privateAttachment}", lines[3].TextContent);
        Assert.Contains("diff-line-added", lines[3].ClassList);
        Assert.Equal([privateTask, privateAttachment], lines[3].QuerySelectorAll("ins.mention-private").Select(item => item.TextContent));
        Assert.Equal("**Old** heading", lines[4].QuerySelector("del")!.TextContent);
        Assert.Contains("diff-line-removed", lines[4].ClassList);
        Assert.Equal((addedBlank, "diff-line-added"), (lines[5].TextContent, lines[5].ClassList.Single(item => item.StartsWith("diff-line-", StringComparison.Ordinal))));
        Assert.Equal((removedBlank, "diff-line-removed"), (lines[6].TextContent, lines[6].ClassList.Single(item => item.StartsWith("diff-line-", StringComparison.Ordinal))));
        Assert.Equal(["↵"], lines[7].QuerySelectorAll(".diff-break").Select(item => item.TextContent));
        Assert.Equal(removedBreak, lines[7].QuerySelector("del .sr-only")!.TextContent);
        Assert.Equal(8, lines.Length);
    }

    [Theory]
    [InlineData("en", "Unchanged lines: 4")]
    [InlineData("ar", "أسطر دون تغيير: 4")]
    public void The_folded_line_is_a_button_that_shows_and_hides_the_lines_it_stands_for(string code, string unchanged)
    {
        UseLanguage(code);
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();

        IElement fold = feed.Find($"#description-changes-{REVISION}-dialog .diff-hidden button");
        Assert.Equal((unchanged, "false"), (fold.TextContent, fold.GetAttribute("aria-expanded")));
        Assert.Equal("BUTTON", fold.TagName);
        Assert.Empty(feed.FindAll($"#description-changes-{REVISION}-dialog .diff-folded .diff-line"));

        fold.Click();

        fold = feed.Find($"#description-changes-{REVISION}-dialog .diff-hidden button");
        Assert.Equal("true", fold.GetAttribute("aria-expanded"));
        Assert.Equal(["One", "Two", "Three", "Four"], feed.FindAll($"#description-changes-{REVISION}-dialog .diff-folded .diff-line").Select(line => line.TextContent));
        Assert.Equal(feed.Find($"#description-changes-{REVISION}-dialog .diff-folded").Id, fold.GetAttribute("aria-controls"));

        fold.Click();

        Assert.Empty(feed.FindAll($"#description-changes-{REVISION}-dialog .diff-folded .diff-line"));
        Assert.Equal("false", feed.Find($"#description-changes-{REVISION}-dialog .diff-hidden button").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("en", "Nothing you can see changed in the description.")]
    [InlineData("ar", "لم يتغيّر في الوصف شيء يمكنك رؤيته.")]
    public void A_diff_with_nothing_the_reader_can_see_says_so_in_one_sentence_and_shows_no_lines(string code, string sentence)
    {
        UseLanguage(code);
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default),
            new DescriptionDiff([new DiffLine(DiffKind.Same, [], [Same("One"), Same("Two"), Same("Three")]), new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Same, string.Empty, MentionKind.Task)])]));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        Assert.Equal(sentence, feed.Find($"#description-changes-{REVISION}-dialog-nothing").TextContent);
        Assert.Empty(feed.FindAll(".description-diff"));
    }

    [Fact]
    public void Words_come_from_the_diff_as_text_never_as_markup()
    {
        UseLanguage("en");
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default),
            new DescriptionDiff([new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "<b onclick=x>bold</b> <script>x</script>")])]));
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

    [Theory]
    [InlineData("en", "This change is no longer in the history.")]
    [InlineData("ar", "لم يعد هذا التغيير في السجل.")]
    public void A_change_the_history_no_longer_has_says_so_in_the_dialog_and_shows_no_diff(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<ITaskActivityService>(service => service.GetDescriptionChangesAsync(0, 0, default), Refusal.UnknownDescriptionChange);
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        IElement dialog = feed.Find($"#description-changes-{REVISION}-dialog");
        Assert.Contains(words, dialog.TextContent, StringComparison.Ordinal);
        Assert.Empty(dialog.QuerySelectorAll(".description-diff"));
    }

    [Fact]
    public async Task An_open_dialog_goes_with_its_own_entry_when_the_feed_drops_the_entry_before_it()
    {
        UseLanguage("en");
        ActivityView later = CHANGE with { Actor = HUDA.AsActor(), At = CHANGE.At.AddMinutes(10), RevisionId = REVISION + 1 };
        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default), [CHANGE, later, .. DefaultServerAnswers.ACTIVITY]);
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();
        Assert.NotEmpty(feed.FindAll($"#description-changes-{REVISION}-dialog .description-diff"));

        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default), [later, .. DefaultServerAnswers.ACTIVITY]);
        await feed.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        feed.WaitForAssertion(() => Assert.Empty(feed.FindAll($"#description-changes-{REVISION}")));
        Assert.Empty(feed.FindAll($"#description-changes-{REVISION}-dialog"));
        Assert.Empty(feed.FindAll($"#description-changes-{REVISION + 1}-dialog .description-diff"));
        Assert.Contains("Huda Nasser", feed.Find($"#description-changes-{REVISION + 1}-dialog p.text-muted").TextContent, StringComparison.Ordinal);
        Assert.Single(Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, 0, default), 1));
    }

    [Fact]
    public void The_name_of_an_item_is_kept_apart_from_the_words_round_it()
    {
        UseLanguage("ar");
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default),
            new DescriptionDiff([new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "راجع "), new DiffPart(DiffKind.Added, "#5 Hero sketch", IsName: true), new DiffPart(DiffKind.Added, " اليوم")])]));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        IElement[] parts = feed.FindAll(".description-diff ins").ToArray();
        Assert.Equal([null, "auto", null], parts.Select(part => part.GetAttribute("dir")));
    }

    [Fact]
    public void The_dialog_says_it_is_loading_until_the_diff_arrives_and_asks_again_each_time_it_opens()
    {
        UseLanguage("en");
        TaskCompletionSource<DescriptionDiff> held = Server.HoldNext<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();
        Assert.Equal("Loading…", feed.Find($"#description-changes-{REVISION}-dialog [role=status]").TextContent.Trim());
        held.SetResult(DIFF);
        feed.WaitForAssertion(() => Assert.NotEmpty(feed.FindAll(".description-diff")));

        feed.Find($"#description-changes-{REVISION}").Click();

        feed.WaitForAssertion(() => Assert.Equal(2, Server.Sent<ITaskActivityService, long>(service => service.GetDescriptionChangesAsync(0, 0, default)).Count));
    }

    [Theory]
    [InlineData("en", "View changes")]
    [InlineData("ar", "عرض التغييرات")]
    public void Agent_activity_opens_the_diff_of_a_description_an_agent_saved(string code, string view)
    {
        UseLanguage(code);
        Server.Answer<ITaskActivityService, IReadOnlyList<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            [new AgentActionView(21, "Set up the rig", 3, new PersonSummary(7, "Sara[bot]", "sara@alnoor.example").AsActor(), DefaultServerAnswers.CONNECTED, CHANGE with { Actor = new PersonSummary(7, "Sara[bot]", "sara@alnoor.example").AsActor() })]);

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
            [new AgentActionView(21, "Set up the rig", 3, MONA.AsActor(), DefaultServerAnswers.CONNECTED, DefaultServerAnswers.ACTIVITY[^1])]);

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

    [Theory]
    [InlineData("en", "Copy earlier text", "Copied", "Private task")]
    [InlineData("ar", "نسخ النص السابق", "نُسخ", "مهمة خاصة")]
    public void The_whole_earlier_text_is_copied_with_folded_lines_line_breaks_and_placeholders_for_private_items(string code, string copy, string copied, string privateTask)
    {
        UseLanguage(code);
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default),
            new DescriptionDiff(
            [
                new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Same, "See "), new DiffPart(DiffKind.Removed, string.Empty, MentionKind.Task), new DiffPart(DiffKind.Added, "later")]),
                new DiffLine(DiffKind.Same, [], [Same("One"), Same("Two"), Same("Three")]),
                new DiffLine(DiffKind.Removed, []),
                new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "never earlier")]),
                new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Same, "Front"), new DiffPart(DiffKind.Removed, "\n"), new DiffPart(DiffKind.Same, "side"), new DiffPart(DiffKind.Same, "Huda", IsName: true)]),
            ]));
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();
        IElement button = feed.Find($"#description-changes-{REVISION}-dialog-copy");
        Assert.Equal(copy, button.TextContent);

        button.Click();

        Assert.Equal($"See {privateTask}\nOne\nTwo\nThree\n\nFront\nsideHuda", JSInterop.VerifyInvoke("navigator.clipboard.writeText").Arguments[0]);
        Assert.Equal(copied, feed.Find($"#description-changes-{REVISION}-dialog-copy").TextContent);
        Assert.Equal(copied, feed.Find($"#description-changes-{REVISION}-dialog [role=status]").TextContent);
    }

    [Fact]
    public void An_earlier_description_that_was_empty_has_no_copy_button()
    {
        UseLanguage("en");
        Server.Answer<ITaskActivityService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default),
            new DescriptionDiff([new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "First text")])]));
        IRenderedComponent<TaskFeed> feed = ShowActivity();

        feed.Find($"#description-changes-{REVISION}").Click();

        Assert.NotEmpty(feed.FindAll(".description-diff"));
        Assert.Empty(feed.FindAll("[id$=-copy]"));
    }

    [Fact]
    public void A_copy_the_browser_blocks_does_not_say_copied()
    {
        UseLanguage("en");
        JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetException(new Microsoft.JSInterop.JSException("Blocked."));
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();

        feed.Find($"#description-changes-{REVISION}-dialog-copy").Click();

        Assert.Equal("Copy earlier text", feed.Find($"#description-changes-{REVISION}-dialog-copy").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_opened_fold_and_the_copy_button_fit_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskFeed> feed = ShowActivity();
        feed.Find($"#description-changes-{REVISION}").Click();
        feed.Find($"#description-changes-{REVISION}-dialog .diff-hidden button").Click();

        AssertFitsAPhone(feed);
    }

    private static DiffLine Same(string text) => new(DiffKind.Same, [new DiffPart(DiffKind.Same, text)]);

    private IRenderedComponent<TaskFeed> ShowActivity()
    {
        IRenderedComponent<TaskFeed> feed = Render<TaskFeed>(parameters => parameters.Add(component => component.TaskId, TASK));
        feed.Find("#feed-mode-All").Change("on");
        return feed;
    }
}
