using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What screens show for an Actor that is no person.</summary>
public sealed class ActorScreenTests : LocalisedContextBase
{
    private static readonly ActorSummary GITHUB = new(null, "GitHub", ActorKind.GitHub);
    private static readonly ActorSummary HASANA = new(null, "Hasana", ActorKind.Hasana);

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
}
