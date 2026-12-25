using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.ActivityGrids;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.ActivityGrids;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What screens show for an Actor that is no person.</summary>
public sealed class ActorScreenTests : LocalisedContextBase
{
    private static readonly ActorSummary GITHUB = new(null, "GitHub", ActorKind.GitHub);
    private static readonly ActorSummary HASANA = new(null, "Hasana", ActorKind.Hasana);
    private static readonly ActorSummary RULE = new(null, "Close finished work", ActorKind.Rule) { Path = "/projects/1/rules/81" };
    private static readonly ActorSummary UNKNOWN_RULE = new(null, string.Empty, ActorKind.Rule) { IsNamed = false };

    public ActorScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_comment_shows_its_name_with_an_icon_in_place_of_a_person_s_picture(string code)
    {
        UseLanguage(code);
        CommentView comment = new(5, GITHUB, "<p>Merged</p>", DefaultServerAnswers.POSTED, IsDeleted: false, IsOwn: false);

        IRenderedComponent<CommentEntry> entry = Render<CommentEntry>(parameters => parameters.Add(component => component.Comment, comment));

        Assert.Equal("GitHub", entry.Find(".font-medium bdi").TextContent);
        Assert.Empty(entry.FindAll("[data-initials]"));
        Assert.NotNull(entry.Find(".avatar-initials[aria-hidden=true] svg"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_Activity_history_names_it(string code)
    {
        UseLanguage(code);
        ActivityView change = new(GITHUB, DefaultServerAnswers.POSTED, ActivityKind.StatusChanged, "InReview", "Approved", null);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, change));

        Assert.Equal("GitHub", sentence.Find("bdi").TextContent);
    }

    [Theory]
    [InlineData("en", "Hasana reached the milestone Ship the beta", "Hasana removed Mona Al-Saud as Project owner")]
    [InlineData("ar", "Hasana حقّق المعلم Ship the beta", "Hasana أزال Mona Al-Saud من ملكية المشروع")]
    public void The_Project_activity_names_Hasana(string code, string reached, string cleared)
    {
        UseLanguage(code);
        ProjectActivityView[] latest =
        [
            new(HASANA, DefaultServerAnswers.POSTED, ProjectActivityKind.MilestoneReached, null, null) { ToLabelOrName = "Ship the beta" },
            new(HASANA, DefaultServerAnswers.POSTED, ProjectActivityKind.OwnerChanged, null, null, FromOwner: new PersonSummary(3, "Mona Al-Saud", "mona@alnoor.example")),
        ];

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, latest));

        Assert.Equal([reached, cleared], list.FindAll(".activity-text").Select(text => text.TextContent.Trim().Replace("\u2068", "").Replace("\u2069", "")));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_Inbox_row_shows_an_icon_in_place_of_a_person_s_picture(string code)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), _ =>
        [
            new InboxItemView(5, NoticeKind.Assigned, GITHUB, 21, 1, "\u2068GitHub\u2069 assigned you \u2068Set up the rig\u2069", DefaultServerAnswers.POSTED, true),
            new InboxItemView(6, NoticeKind.TriageTargetPassed, HASANA, 22, 1, "Review shots passed the triage target", DefaultServerAnswers.POSTED, true),
        ]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal("\u2068GitHub\u2069", page.Find("#inbox-item-5 .inbox-who").TextContent);
        IElement[] marks = page.FindAll(".avatar-initials-sm svg").ToArray();
        Assert.Equal(2, marks.Length);
        Assert.NotEqual(marks[0].InnerHtml, marks[1].InnerHtml);
        Assert.Empty(page.FindAll("[data-initials]"));
    }

    [Theory]
    [InlineData("en", "Who started it", "Started by a change of Mona Al-Saud", "A rule")]
    [InlineData("ar", "من شغّلها", "شغّلها تغيير من Mona Al-Saud", "إجراء تلقائي")]
    public void What_a_Rule_did_names_and_opens_the_Rule_and_tells_who_started_it_once_asked(string code, string ask, string started, string hidden)
    {
        UseLanguage(code);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), []);
        Server.Answer<ITaskActivityService, IReadOnlyList<ActivityView>>(service => service.GetActivityAsync(0, default),
        [
            new ActivityView(UNKNOWN_RULE, DefaultServerAnswers.POSTED, ActivityKind.StatusChanged, "ToDo", "InProgress", null),
            new ActivityView(RULE, DefaultServerAnswers.POSTED, ActivityKind.StatusChanged, "InProgress", "Done", null) { Id = 7, SetOffBy = new ActorSummary(3, "Mona Al-Saud", ActorKind.Person) },
        ]);
        IRenderedComponent<TaskFeed> feed = Render<TaskFeed>(parameters => parameters.Add(component => component.TaskId, 21));
        feed.Find("#feed-mode-All").Change("All");

        Assert.Equal(("Close finished work", "/projects/1/rules/81"), (feed.Find("#task-feed a").TextContent, feed.Find("#task-feed a").GetAttribute("href")));
        Assert.Contains(feed.FindAll(".activity-text"), text => text.TextContent.Trim().StartsWith(hidden, StringComparison.Ordinal));
        IElement opener = Assert.Single(feed.FindAll(".rule-starter-open"));
        Assert.Equal(ask, opener.TextContent);
        Assert.Equal(("rule-starter-7", "rule-starter-7 activity-7"), (opener.Id, opener.GetAttribute("aria-labelledby")));
        Assert.Contains("Close finished work", feed.Find("#activity-7").TextContent);
        Assert.Empty(feed.FindAll(".rule-starter"));

        opener.Click();

        Assert.Equal(started, feed.Find(".rule-starter").TextContent);
    }

    [Theory]
    [InlineData("en", "moved by the rule “Close finished work”", "moved by a rule")]
    [InlineData("ar", "نقلته القاعدة «Close finished work»", "نقلته إحدى القواعد")]
    public void A_Due_date_a_Rule_moved_later_gives_the_Rule_as_the_reason(string code, string named, string hidden)
    {
        UseLanguage(code);

        Assert.EndsWith(named, Moved(RULE, "2026-12-25"));
        Assert.EndsWith(hidden, Moved(UNKNOWN_RULE, "2026-12-25"));
        Assert.DoesNotContain(named, Moved(RULE, "2026-12-15"));

        string Moved(ActorSummary actor, string to) => SentenceOf(new ActivityView(actor, DefaultServerAnswers.POSTED, ActivityKind.DueDateChanged, "2026-12-20", to, null));
    }

    [Theory]
    [InlineData("en", "“Close finished work”", "A rule", "changed the status from To do to In progress", "reached the milestone Alpha", "closed Set up the rig as Done")]
    [InlineData("ar", "«Close finished work»", "إجراء تلقائي", "غيّر الحالة من للتنفيذ إلى قيد التنفيذ", "حقّق المعلم Alpha", "أغلق Set up the rig بالحالة «تم»")]
    public void Every_activity_sentence_starts_with_the_Rule_the_reader_knows_or_with_a_rule(string code, string named, string hidden, string onTask, string onProject, string inGrid)
    {
        UseLanguage(code);
        Server.Answer<IActivityGridService, ActivityGridDayView>(service => service.GetDayAsync(default!, default), new ActivityGridDayView(
        [
            new FinishedWorkView(FinishedWorkKind.TaskClosed, RULE, DefaultServerAnswers.POSTED, "Set up the rig") { Status = WorkStatus.Done },
            new FinishedWorkView(FinishedWorkKind.TaskClosed, UNKNOWN_RULE, DefaultServerAnswers.POSTED, "Set up the rig") { Status = WorkStatus.Done },
        ], false, 0));

        IRenderedComponent<ProjectActivityList> project = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, new[] { Reached(RULE), Reached(UNKNOWN_RULE) }));
        IRenderedComponent<ActivityGridDayList> grid = Render<ActivityGridDayList>(parameters => parameters
            .Add(list => list.Subject, new ActivityGridSubject(ActivityGridSubjectKind.Project, DefaultServerAnswers.LAUNCH))
            .Add(list => list.Day, new DateOnly(2026, 12, 8)));

        Assert.Equal([$"{named} {onTask}", $"{hidden} {onTask}"], new[] { Started(RULE), Started(UNKNOWN_RULE) });
        Assert.Equal([$"{named} {onProject}", $"{hidden} {onProject}"], SentencesOf(project));
        Assert.Equal([$"{named} {inGrid}", $"{hidden} {inGrid}"], SentencesOf(grid));

        string Started(ActorSummary actor) => SentenceOf(new ActivityView(actor, DefaultServerAnswers.POSTED, ActivityKind.StatusChanged, "ToDo", "InProgress", null));

        static ProjectActivityView Reached(ActorSummary actor) => new(actor, DefaultServerAnswers.POSTED, ProjectActivityKind.MilestoneReached, null, null) { ToLabelOrName = "Alpha" };
    }

    [Theory]
    [InlineData("en", "Started because its day came")]
    [InlineData("ar", "شغّلها حلول يومها")]
    public void A_Rule_nobody_started_tells_that_its_day_came(string code, string started)
    {
        UseLanguage(code);
        IRenderedComponent<RuleStarter> starter = Render<RuleStarter>(parameters => parameters.Add(item => item.Id, "rule-starter-7").Add(item => item.EntryId, "activity-7")
            .Add(item => item.Actor, new ActorSummary(null, "Hasana", ActorKind.Hasana)));

        starter.Find("button").Click();

        Assert.Equal(started, starter.Find(".rule-starter").TextContent);
    }

    [Theory]
    [InlineData("en", "made|changed|switched on|switched off|deleted")]
    [InlineData("ar", "أنشأ|غيّر|فعّل|أوقف|حذف")]
    public void The_Project_activity_tells_what_became_of_its_Rules(string code, string verbs)
    {
        UseLanguage(code);
        ProjectActivityKind[] kinds = [ProjectActivityKind.RuleMade, ProjectActivityKind.RuleChanged, ProjectActivityKind.RuleSwitchedOn, ProjectActivityKind.RuleSwitchedOff, ProjectActivityKind.RuleDeleted];
        ActorSummary mona = new(3, "Mona", ActorKind.Person);

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, kinds.Select(kind => new ProjectActivityView(mona, DefaultServerAnswers.POSTED, kind, null, null) { ToLabelOrName = "Close" }).ToArray()));

        Assert.All(list.FindAll(".activity-text").Zip(verbs.Split('|')), pair =>
        {
            Assert.StartsWith($"Mona {pair.Second}", pair.First.TextContent.Trim());
            Assert.Contains("Close", pair.First.TextContent);
        });
    }

    private static IEnumerable<string> SentencesOf<TList>(IRenderedComponent<TList> list) where TList : IComponent => list.FindAll(".activity-text").Select(text => Flat(text.TextContent).Trim());

    private string SentenceOf(ActivityView entry) =>
        Flat(string.Concat(Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, entry)).Nodes.Select(node => node.TextContent))).Trim();
}
