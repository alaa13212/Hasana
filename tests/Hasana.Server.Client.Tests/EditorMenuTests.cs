using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Mentions;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class EditorMenuTests : LocalisedContextBase
{
    private const string BODY = "#comment-body";
    private const string MENU = $"{BODY}-menu";
    private const string SITE = "http://localhost";

    private static readonly IReadOnlyList<MentionSuggestion> FOUND =
    [
        new() { Link = new MentionLink(MentionKind.Person, 10), Name = "هدى الحربي", Places = ["Design", "الإنتاج"], IsLetIn = true },
        new() { Link = new MentionLink(MentionKind.Team, 3), Name = "Design" },
        new() { Link = new MentionLink(MentionKind.Task, 118), Name = "Design the [cover]", Places = ["Launch"], IsClosed = true },
    ];

    private readonly StubBrowserTextArea _textArea = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public EditorMenuTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<TimeProvider>(_clock);
        AnswerSuggestions(FOUND);
    }

    [Theory]
    [InlineData("en", "Design, الإنتاج", "Mentioning them lets them read this task", "Team", "#118 · Closed · Launch", "3 results")]
    [InlineData("ar", "Design، الإنتاج", "الإشارة إليه تتيح له قراءة هذه المهمة", "فريق", "#118 · مغلقة · Launch", "3 نتائج")]
    public async Task An_at_sign_lists_people_and_work_with_what_tells_each_apart_and_who_a_Mention_lets_in(string code, string teams, string letsIn, string team, string task, string count)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync("@");

        IReadOnlyList<IElement> options = pane.FindAll($"{MENU} [role=option]");
        Assert.Equal(["هدى الحربي", "Design", "Design the [cover]"], options.Select(option => option.QuerySelector(".editor-menu-name")!.TextContent));
        Assert.Equal([teams, team, task], options.Select(option => Words(option.QuerySelector(".picker-option-note")!)));
        Assert.Equal([letsIn], pane.FindAll($"{MENU} .editor-menu-hint").Select(hint => hint.TextContent));
        Assert.Equal(count, pane.Find($"{MENU}-count[role=status]").TextContent);
        Assert.Equal(["true", "false", "false"], options.Select(option => option.GetAttribute("aria-selected")));
        Assert.Equal(new EditorBox { Id = MENU[1..], ListId = $"{MENU[1..]}-options", OptionId = $"{MENU[1..]}-option-0" }, _textArea.Boxes[^1]);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task What_is_typed_is_searched_once_typing_pauses_on_the_task_and_project_written_on()
    {
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync("@");
        Task first = TypeAsync("@d");
        Task last = TypeAsync("@des ");
        await first;
        Assert.Single(Sent());
        _clock.Advance(TimeSpan.FromSeconds(1));
        await last;

        Assert.Equal([(string.Empty, DefaultServerAnswers.SETUP_TASK, DefaultServerAnswers.LAUNCH), ("des", DefaultServerAnswers.SETUP_TASK, DefaultServerAnswers.LAUNCH)],
            Sent().Select(form => (form.Text, form.TaskId!.Value, form.ProjectId!.Value)));
    }

    [Fact]
    public async Task The_description_asks_for_its_own_task_and_a_text_on_no_task_for_none()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.EditDescription();
        await pane.InvokeAsync(() => _textArea.Started[^1].Typed("@"));

        Assert.Equal(DefaultServerAnswers.SETUP_TASK, Assert.Single(Sent()).TaskId);

        IRenderedComponent<StatusUpdateComments> comments = Render<StatusUpdateComments>(parameters => parameters.Add(component => component.StatusUpdateId, 5).Add(component => component.ProjectId, 1));
        await comments.InvokeAsync(() => _textArea.Started[^1].Typed("@"));

        Assert.Equal((null, 1), (Sent()[^1].TaskId, Sent()[^1].ProjectId));
        Assert.NotEmpty(comments.FindAll("[role=option]"));
    }

    [Fact]
    public async Task The_description_of_a_project_finds_the_same_kinds_with_its_own_tasks_first()
    {
        IRenderedComponent<ProjectDescription> description = Render<ProjectDescription>(parameters => parameters
            .Add(component => component.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(component => component.Overview, DefaultServerAnswers.LAUNCH_OVERVIEW));
        description.Find("#edit-project-description").Click();

        await description.InvokeAsync(() => _textArea.Started[^1].Typed("@"));

        Assert.Equal((null, DefaultServerAnswers.LAUNCH), (Assert.Single(Sent()).TaskId, Sent()[0].ProjectId));
        Assert.Equal(FOUND.Count, description.FindAll("[role=option]").Count);
    }

    [Fact]
    public async Task The_arrow_keys_go_round_the_options_and_Enter_puts_the_selected_Mention_in_place_of_what_was_typed()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await TypeAsync("@");

        await PressAsync("ArrowUp");
        Assert.Equal("Design the [cover]", pane.Find($"{MENU} [aria-selected=true] .editor-menu-name").TextContent);
        Assert.Equal($"{MENU[1..]}-option-2", _textArea.Boxes[^1]!.OptionId);
        await PressAsync("ArrowDown");
        await PressAsync("ArrowUp");
        await PressAsync("Enter");

        Assert.Equal([@"[#118 Design the \[cover\]](hasana:task/118) "], _textArea.Replaced);
        Assert.Equal(_textArea.Replaced[0], pane.Find(BODY).GetAttribute("value"));
        Assert.Empty(pane.FindAll(MENU));
        Assert.Null(_textArea.Boxes[^1]);
    }

    [Fact]
    public async Task Enter_pressed_before_the_search_answers_picks_the_best_match_of_what_was_typed()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await TypeAsync("@");
        AnswerSuggestions([FOUND[1]]);
        Task typing = TypeAsync("@des");
        Assert.True(_textArea.Boxes[^1]!.IsBusy);

        Task pressing = PressAsync("Enter");
        Assert.Empty(_textArea.Replaced);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(typing, pressing);

        Assert.Equal(["[Design](hasana:team/3) "], _textArea.Replaced);
    }

    [Fact]
    public async Task A_click_picks_an_option_and_null_closes_the_menu()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await TypeAsync("@");
        await TypeAsync(null);
        Assert.Empty(pane.FindAll(MENU));

        await TypeAsync("@");
        pane.Find($"{MENU}-option-0").Click();

        Assert.Equal(["[@هدى الحربي](hasana:person/10) "], _textArea.Replaced);
    }

    [Theory]
    [InlineData("en", "Type a name or a task's number", "Nothing matches “zz”.")]
    [InlineData("ar", "اكتب اسمًا أو رقم مهمة", "لا شيء يطابق «zz».")]
    public async Task An_empty_menu_says_what_to_type_and_what_matched_nothing(string code, string hint, string nothing)
    {
        UseLanguage(code);
        AnswerSuggestions([]);
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync("@");
        Assert.Equal(hint, pane.Find($"{MENU} .picker-none").TextContent.Trim());
        await SearchAsync("@zz");
        Assert.Equal(nothing, pane.Find($"{MENU} .picker-none").TextContent.Trim());
        Assert.Null(_textArea.Boxes[^1]!.OptionId);
    }

    [Fact]
    public async Task Words_after_a_name_that_match_nothing_close_the_menu_and_are_not_searched_again()
    {
        AnswerSuggestions([]);
        IRenderedComponent<TaskPane> pane = Show();

        await SearchAsync("@home at");
        Assert.Empty(pane.FindAll(MENU));
        await SearchAsync("@home at five");
        Assert.Single(Sent());
        await SearchAsync("@home");

        Assert.Equal(2, Sent().Count);
        Assert.NotEmpty(pane.FindAll(MENU));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_refused_search_shows_why(string code)
    {
        UseLanguage(code);
        Server.Refuse<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default), Refusal.SearchTooLong);
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync("@");

        Assert.NotEmpty(pane.Find($"{MENU} [role=alert]").TextContent);
        Assert.Empty(pane.FindAll($"{MENU} .picker-none"));
    }

    [Fact]
    public async Task A_failed_search_closes_the_menu_and_both_menus_work_afterwards()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await TypeAsync("@");
        Server.Answer<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default), () => throw new HttpRequestException("No connection"));

        await SearchAsync("@des");

        await AssertMenusWorkAfterwardsAsync(pane);
    }

    [Fact]
    public async Task A_search_that_never_answers_ends_after_its_limit_and_both_menus_work_afterwards()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await TypeAsync("@");
        Server.Hold<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default));
        Task typing = TypeAsync("@");
        Task pressing = PressAsync("Enter");
        Assert.True(_textArea.Boxes[^1]!.IsBusy);

        _clock.Advance(EditorMenu.SEARCH_LIMIT);
        await Task.WhenAll(typing, pressing);

        await AssertMenusWorkAfterwardsAsync(pane);
    }

    [Fact]
    public async Task A_slash_opens_its_menu_while_a_search_never_answers()
    {
        IRenderedComponent<TaskPane> pane = Show();
        Server.Hold<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default));
        Task searching = TypeAsync("@");

        await TypeAsync("/quote");
        await PressAsync("Enter");
        await searching;

        Assert.Equal(EditorFormat.Quote, Assert.Single(_textArea.Formats));
    }

    [Theory]
    [InlineData("en", "/", 14, "Heading 1")]
    [InlineData("en", "/li", 4, "Link")]
    [InlineData("en", "/quote", 1, "Quote")]
    [InlineData("ar", "/", 14, "عنوان 1")]
    [InlineData("ar", "/اقتباس", 1, "اقتباس")]
    [InlineData("ar", "/quote", 1, "اقتباس")]
    [InlineData("ar", "/heading 2", 1, "عنوان 2")]
    public async Task A_slash_offers_what_the_bar_does_by_its_name_in_the_interfaces_language_and_in_English(string code, string typed, int count, string first)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync(typed);

        IReadOnlyList<IElement> options = pane.FindAll($"{MENU} [role=option]");
        Assert.Equal((count, first), (options.Count, options[0].TextContent.Trim()));
        Assert.Empty(Sent());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task A_picked_format_link_or_Mention_takes_out_what_was_typed_and_does_what_its_button_does()
    {
        IRenderedComponent<TaskPane> pane = Show();

        await TypeAsync("/quote");
        await PressAsync("Tab");
        Assert.Equal((EditorFormat.Quote, string.Empty), (Assert.Single(_textArea.Formats), Assert.Single(_textArea.Replaced)));

        await TypeAsync("/link");
        await PressAsync("Enter");
        Assert.NotNull(pane.Find($"{BODY}-link"));

        await TypeAsync("/mention");
        await PressAsync("Enter");
        Assert.Equal(['@'], _textArea.Signs);

        await TypeAsync("/nothing");
        Assert.Empty(pane.FindAll(MENU));
    }

    [Theory]
    [InlineData("en", "Mention")]
    [InlineData("ar", "إشارة")]
    public async Task The_button_of_the_bar_opens_the_same_menu_and_says_whether_it_is_open(string code, string name)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Equal((name, "false"), (Button(pane).GetAttribute("aria-label"), Button(pane).GetAttribute("aria-expanded")));

        Button(pane).Click();
        await TypeAsync("@");

        Assert.Equal(['@'], _textArea.Signs);
        Assert.Equal("true", Button(pane).GetAttribute("aria-expanded"));

        await TypeAsync(null);
        await TypeAsync("/");
        Assert.Equal("false", Button(pane).GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("en", "Open", "Change", "Remove link")]
    [InlineData("ar", "فتح", "تغيير", "إزالة الرابط")]
    public async Task A_pressed_link_offers_to_open_change_and_remove_it(string code, string open, string change, string remove)
    {
        UseLanguage(code);
        LinkText link = new("our site", "https://example.com/");
        _textArea.Link = link;
        _textArea.Answer = "our site";
        IRenderedComponent<TaskPane> pane = Show();

        await PressLinkAsync(pane, link);

        Assert.Equal([open, change, remove], pane.FindAll($"{BODY}-link-actions > *").Select(action => action.TextContent.Trim()));
        Assert.Equal(("https://example.com/", "_blank"), (pane.Find($"{BODY}-link-actions-open").GetAttribute("href"), pane.Find($"{BODY}-link-actions-open").GetAttribute("target")));
        Assert.Equal($"{BODY[1..]}-link-actions", _textArea.Boxes[^1]!.Id);
        AssertFitsAPhone(pane);

        pane.Find($"{BODY}-link-actions-remove").Click();
        Assert.Equal([new LinkText("our site", string.Empty)], _textArea.Links);
        Assert.Empty(pane.FindAll($"{BODY}-link-actions"));
        Assert.Null(_textArea.Boxes[^1]);

        await PressLinkAsync(pane, link);
        pane.Find($"{BODY}-link-actions-change").Click();
        Assert.Equal("https://example.com/", pane.Find($"{BODY}-link-address").GetAttribute("value"));
        Assert.Empty(pane.FindAll($"{BODY}-link-actions"));
    }

    [Fact]
    public async Task The_actions_of_a_link_close_when_the_cursor_leaves_it_and_open_no_address_a_reader_could_not()
    {
        IRenderedComponent<TaskPane> pane = Show();

        await PressLinkAsync(pane, new LinkText("run", "javascript:alert(1)"));
        Assert.Empty(pane.FindAll($"{BODY}-link-actions-open"));
        await PressLinkAsync(pane, null);

        Assert.Empty(pane.FindAll($"{BODY}-link-actions"));
    }

    [Theory]
    [InlineData("/projects/1?view=board&task=22", MentionKind.Task, 22)]
    [InlineData("/?task=22", MentionKind.Task, 22)]
    [InlineData("/projects/1?view=overview", MentionKind.Project, 1)]
    [InlineData("/teams/3/", MentionKind.Team, 3)]
    [InlineData("/portfolios/7", MentionKind.Portfolio, 7)]
    public async Task A_pasted_address_of_an_item_becomes_a_Mention_of_it(string path, MentionKind kind, long id)
    {
        Server.Answer<IMentionService, MentionQuery, FoundMention>(service => service.FindAsync(default!, default),
            query => new FoundMention(new MentionedItem(new MentionLink(query.Kind, query.Id), "Cover", null)));
        IRenderedComponent<TaskPane> pane = Show();

        LinkText? pasted = await pane.InvokeAsync(() => _textArea.Started[0].AddressPasted(SITE + path));

        MentionLink link = new(kind, id);
        Assert.Equal(new LinkText(link.TextFor("Cover"), link.ToAddress()), pasted);
    }

    [Theory]
    [InlineData($"{SITE}/projects/1/settings")]
    [InlineData($"{SITE}/projects/1?task=22&file=3")]
    [InlineData($"{SITE}/projects/x")]
    [InlineData($"{SITE}/goals/1")]
    [InlineData("https://example.com/projects/1")]
    public async Task A_pasted_address_of_anything_else_stays_a_link_and_asks_nothing(string address)
    {
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Null(await pane.InvokeAsync(() => _textArea.Started[0].AddressPasted(address)));
        Assert.Empty(Server.CallsTo<IMentionService>(service => service.FindAsync(default!, default)));
    }

    [Fact]
    public async Task An_item_the_writer_may_not_read_stays_a_link_and_its_Mention_opens_nothing()
    {
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Null(await pane.InvokeAsync(() => _textArea.Started[0].AddressPasted($"{SITE}/projects/9")));
        Assert.Null(await pane.InvokeAsync(() => _textArea.Started[0].MentionPressed("hasana:project/9")));
    }

    [Fact]
    public async Task A_pressed_Mention_opens_the_page_of_its_item()
    {
        Server.Answer<IMentionService, FoundMention>(service => service.FindAsync(default!, default), new FoundMention(new MentionedItem(new MentionLink(MentionKind.Task, 22), "Cover", "/projects/1?task=22")));
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal("/projects/1?task=22", await pane.InvokeAsync(() => _textArea.Started[0].MentionPressed("hasana:task/22")));
    }

    private static string Words(IElement element) => element.TextContent.Trim();

    private static IElement Button(IRenderedComponent<TaskPane> pane) => pane.Find($"{BODY}-mention-open");

    private Task PressLinkAsync(IRenderedComponent<TaskPane> pane, LinkText? link) => pane.InvokeAsync(() => _textArea.Started[0].LinkPressed(link));

    private Task TypeAsync(string? typed) => _textArea.Started[0].Typed(typed);

    private Task PressAsync(string key) => _textArea.Started[0].MenuKeyPressed(key);

    private async Task SearchAsync(string typed)
    {
        Task typing = TypeAsync(typed);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }

    /// <summary>Checks that no menu shows and Enter picks nothing, and then that each sign opens its menu again.</summary>
    private async Task AssertMenusWorkAfterwardsAsync(IRenderedComponent<TaskPane> pane)
    {
        Assert.Empty(pane.FindAll(MENU));
        Assert.Null(_textArea.Boxes[^1]);
        await PressAsync("Enter");
        Assert.Empty(_textArea.Replaced);

        await TypeAsync("/quote");
        await PressAsync("Enter");
        Assert.Equal(EditorFormat.Quote, Assert.Single(_textArea.Formats));

        AnswerSuggestions(FOUND);
        await SearchAsync("@desi");
        Assert.Equal(FOUND.Count, pane.FindAll($"{MENU} [role=option]").Count);
    }

    private IReadOnlyList<MentionSuggestForm> Sent() => Server.Sent<IMentionService, MentionSuggestForm>(service => service.SuggestAsync(default!, default));

    private void AnswerSuggestions(IReadOnlyList<MentionSuggestion> found) =>
        Server.Answer<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default), found);

    private IRenderedComponent<TaskPane> Show() => WaitUntilEditable(Render<TaskPane>(parameters => parameters
        .Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)
        .AddCascadingValue(DefaultServerAnswers.ADMIN)));
}
