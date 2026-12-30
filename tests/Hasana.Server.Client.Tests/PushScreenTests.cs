using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class PushScreenTests : LocalisedContextBase
{
    private const string KEY = "the-public-key";

    private static readonly TimeSpan HOUR = TimeSpan.FromHours(1);

    private static readonly PushDeviceView HERE = new(7, PushBrowser.Edge, PushSystem.Windows, DefaultServerAnswers.POSTED, true, false);
    private static readonly PushDeviceView PHONE = new(8, PushBrowser.Chrome, PushSystem.Android, DefaultServerAnswers.POSTED, false, false);

    public static readonly TheoryData<Exception> FAILURES =
        new((IEnumerable<Exception>)[new HttpRequestException("offline"), new RemoteServiceException("broken", 500), new RefusedException(Refusal.UnknownPerson)]);

    private readonly StubBrowserStorage _storage = new();

    public PushScreenTests() => Services.AddSingleton<IBrowserStorage>(_storage);

    [Theory]
    [InlineData("en", "Get a message on this device when something needs you.", "Turn on", "Push messages are on for this device.")]
    [InlineData("ar", "استقبل إشعارًا على هذا الجهاز عندما يحتاج إليك أمر.", "تشغيل", "الإشعارات الفورية تعمل على هذا الجهاز.")]
    public void The_Inbox_offers_push_for_this_device_and_turns_it_on(string code, string offer, string turnOn, string on)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Askable;
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        Assert.Equal((offer, turnOn), (page.Find("#push-offer p").TextContent, page.Find("#push-turn-on").TextContent.Trim()));
        AssertFitsAPhone(page);
        AnswerWith(new PushSetup(KEY, true, [HERE]));

        page.Find("#push-turn-on").Click();

        Assert.Equal(KEY, Push.RegisteredKey);
        Assert.Equal(StubBrowserPush.REGISTRATION.Address, Assert.Single(TurnedOn()).Address);
        Assert.Equal(on, page.Find("#push-offer").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Dismissing_the_line_is_final_on_the_device(string code)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Askable;
        IRenderedComponent<PushOffer> offer = Render<PushOffer>();
        Assert.NotEmpty(offer.Find("#push-dismiss").GetAttribute("aria-label")!);

        offer.Find("#push-dismiss").Click();

        Assert.Empty(offer.FindAll("#push-offer"));
        Assert.Empty(Render<PushOffer>().FindAll("#push-offer"));
    }

    [Theory]
    [InlineData(PushAbility.Unsupported)]
    [InlineData(PushAbility.Blocked)]
    public void Nothing_is_offered_where_push_cannot_be_turned_on(PushAbility ability)
    {
        Push.Ability = ability;

        Assert.Empty(Render<PushOffer>().FindAll("#push-offer"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(KEY, true)]
    public void Nothing_is_offered_by_an_install_without_keys_or_once_push_is_on(string? key, bool isOn)
    {
        Push.Ability = PushAbility.Allowed;
        AnswerWith(new PushSetup(key, isOn, []));

        Assert.Empty(Render<PushOffer>().FindAll("#push-offer"));
    }

    [Theory]
    [InlineData("en", "This browser blocks messages from Hasana.")]
    [InlineData("ar", "يحظر هذا المتصفح إشعارات Hasana.")]
    public void Refusing_the_browsers_question_tells_how_to_allow_messages(string code, string blocked)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Askable;
        Push.Answer = PushAbility.Blocked;
        IRenderedComponent<PushOffer> offer = Render<PushOffer>();

        offer.Find("#push-turn-on").Click();

        Assert.StartsWith(blocked, offer.Find("#push-offer p").TextContent, StringComparison.Ordinal);
        Assert.Empty(TurnedOn());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_iPhone_is_shown_how_to_add_Hasana_to_the_Home_Screen(string code)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.NeedsHomeScreen;

        Assert.Equal(NoticeChannelsPage.ROUTE, Render<PushOffer>().Find("#push-steps").GetAttribute("href"));
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Equal(3, page.FindAll("#push-steps li").Count);
        Assert.Empty(page.FindAll("#push-turn-on"));
    }

    [Theory]
    [InlineData("en", "Notice channels", "Edge on Windows", "Chrome on Android", "Remove")]
    [InlineData("ar", "قنوات الإشعارات", "Edge على Windows", "Chrome على Android", "إزالة")]
    public void The_page_lists_the_persons_devices_and_removes_any(string code, string title, string here, string phone, string remove)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Allowed;
        Push.Held = StubBrowserPush.REGISTRATION;
        AnswerWith(new PushSetup(KEY, true, [HERE, PHONE]));
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        AssertFitsAPhone(page);
        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal([here, phone], page.FindAll("#push-device-list .font-medium").Select(name => name.TextContent));
        Assert.Equal([1, 0], page.FindAll("#push-device-list li").Select(row => row.QuerySelectorAll(".badge").Length));
        IElement removing = page.Find("#remove-push-device-8");
        Assert.Equal(remove, removing.TextContent.Trim());
        Assert.Contains(phone, removing.GetAttribute("aria-label"), StringComparison.Ordinal);

        removing.Click();
        Assert.NotNull(Push.Held);
        page.Find("#push-turn-off").Click();

        Assert.Equal([8L, 7L], Server.Sent<IPushDeviceService, long>(service => service.RemoveAsync(default, default)));
        Assert.Null(Push.Held);
    }

    [Theory]
    [InlineData("en", "Whoever runs Hasana has to set its https address and its secret key first.")]
    [InlineData("ar", "على من يشغّل Hasana أن يضبط عنوانه الذي يبدأ بـ https ومفتاحه السري أولًا.")]
    public void The_page_says_when_the_install_cannot_send_push(string code, string words)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Askable;
        AnswerWith(new PushSetup(null, false, []));

        Assert.EndsWith(words, Render<NoticeChannelsPage>().FindAll("#push-here p")[^1].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_registration_is_dropped_and_told()
    {
        Push.Ability = PushAbility.Askable;
        Server.Refuse<IPushDeviceService>(service => service.TurnOnAsync(default!, default), Refusal.UnknownPushService);
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        page.Find("#push-turn-on").Click();

        Assert.Contains("push service", page.Find("#push-here [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Null(Push.Held);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Turning_push_off_where_it_ended_meanwhile_shows_it_off_and_no_refusal(string code)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Allowed;
        Push.Held = StubBrowserPush.REGISTRATION;
        AnswerWith(new PushSetup(KEY, true, [HERE]));
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        Server.Refuse<IPushDeviceService>(service => service.RemoveAsync(default, default), Refusal.UnknownPushDevice);
        AnswerWith(new PushSetup(KEY, false, []));

        page.Find("#push-turn-off").Click();

        Assert.NotNull(page.Find("#push-turn-on"));
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Null(Push.Held);
    }

    [Fact]
    public void A_browser_that_cannot_register_says_so()
    {
        Push.Ability = PushAbility.Askable;
        Push.Offered = null;
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        page.Find("#push-turn-on").Click();

        Assert.Contains("could not turn push messages on", page.Find("#push-here [role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Opening_Hasana_renews_the_device_under_the_key_of_now()
    {
        Push.Ability = PushAbility.Allowed;
        AnswerWith(new PushSetup(KEY, true, []));

        Render<PushKeeper>();

        Assert.Equal(KEY, Push.RegisteredKey);
        Assert.Single(Server.CallsTo<IPushDeviceService>(service => service.RenewAsync(default!, default)));
        Assert.NotNull(Push.Held);
    }

    [Fact]
    public async Task Using_an_open_page_or_opening_a_message_in_it_renews_the_device_at_most_once_an_hour()
    {
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        StubBrowserDocument document = new();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton<IBrowserDocument>(document);
        Push.Ability = PushAbility.Allowed;
        AnswerWith(new PushSetup(KEY, true, [HERE]));
        IRenderedComponent<PushKeeper> keeper = Render<PushKeeper>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        clock.Advance(HOUR - TimeSpan.FromSeconds(1));
        await document.ShowAsync();
        navigation.NavigateTo("/inbox");
        Assert.Equal(1, Renewals());

        clock.Advance(TimeSpan.FromSeconds(1));
        await document.ShowAsync();
        Assert.Equal(2, Renewals());
        clock.Advance(HOUR);
        navigation.NavigateTo("/teams");
        Assert.Equal(3, Renewals());
        clock.Advance(HOUR);
        await Push.OpenAsync("http://localhost/inbox?view=all&item=12");
        Assert.Equal(4, Renewals());

        await keeper.Instance.DisposeAsync();
        clock.Advance(HOUR);
        await document.ShowAsync();
        navigation.NavigateTo("/teams");
        Assert.Equal(4, Renewals());
    }

    [Fact]
    public async Task A_renewal_that_failed_is_made_again_at_the_next_use()
    {
        StubBrowserDocument document = new();
        Services.AddSingleton<IBrowserDocument>(document);
        Push.Ability = PushAbility.Allowed;
        Server.Fault<IPushDeviceService, PushSetup>(service => service.GetAsync(default), new HttpRequestException("offline"));
        Render<PushKeeper>();
        AnswerWith(new PushSetup(KEY, true, [HERE]));

        await document.ShowAsync();

        Assert.Equal(1, Renewals());
    }

    [Fact]
    public async Task A_renewal_the_browser_gave_no_registration_for_is_made_again_at_the_next_use()
    {
        StubBrowserDocument document = new();
        Services.AddSingleton<IBrowserDocument>(document);
        Push.Ability = PushAbility.Allowed;
        Push.Offered = null;
        AnswerWith(new PushSetup(KEY, true, [HERE]));
        Render<PushKeeper>();
        Assert.Equal(0, Renewals());
        Push.Offered = StubBrowserPush.REGISTRATION;

        await document.ShowAsync();

        Assert.Equal(1, Renewals());
    }

    [Theory]
    [InlineData("en", "for 3 days gets none until you open it there again.")]
    [InlineData("ar", "منذ 3 أيام لا تصل إليه الإشعارات حتى تفتحه عليه من جديد.")]
    public void The_page_says_after_how_many_days_push_stops(string code, string words)
    {
        UseLanguage(code);

        Assert.Contains(words, Render<NoticeChannelsPage>().Find("#push-devices").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_registration_Hasana_does_not_know_for_the_person_is_dropped()
    {
        Push.Ability = PushAbility.Allowed;
        Push.Held = StubBrowserPush.REGISTRATION;
        Server.Answer<IPushDeviceService, bool>(service => service.RenewAsync(default!, default), false);

        Render<PushKeeper>();

        Assert.Null(Push.Held);
        Assert.Null(Push.RegisteredKey);
    }

    [Theory]
    [MemberData(nameof(FAILURES))]
    public void A_renewal_that_cannot_be_made_leaves_the_page_and_the_registration_alone(Exception failure)
    {
        Push.Ability = PushAbility.Allowed;
        Push.Held = StubBrowserPush.REGISTRATION;
        Server.Fault<IPushDeviceService, PushSetup>(service => service.GetAsync(default), failure);

        Render<PushKeeper>();

        Assert.NotNull(Push.Held);
        Assert.Empty(Server.CallsTo<IPushDeviceService>(service => service.RenewAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Push messages are on for this device.", "Gets no messages until you next open Hasana there, signed in.")]
    [InlineData("ar", "الإشعارات الفورية تعمل على هذا الجهاز.", "لن تصل إليه الإشعارات حتى تفتح Hasana عليه من جديد بعد تسجيل الدخول.")]
    public void A_quiet_device_is_still_on_and_listed(string code, string on, string quiet)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Allowed;
        AnswerWith(new PushSetup(KEY, true, [HERE with { IsQuiet = true }, PHONE with { IsQuiet = true }]));

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Equal(on, page.Find("#push-here [role=status]").TextContent);
        Assert.Equal(2, page.FindAll("#push-device-list li").Count);
        Assert.DoesNotContain(quiet, page.Find("#push-device-7").TextContent, StringComparison.Ordinal);
        Assert.Contains(quiet, page.Find("#push-device-8").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Two_devices_alike_last_used_at_once_are_told_apart(string code)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Allowed;
        AnswerWith(new PushSetup(KEY, false, [PHONE, PHONE with { Id = 9 }]));

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Equal(2, page.FindAll("#push-device-list .font-medium").Select(name => name.TextContent).Distinct().Count());
        Assert.NotEqual(page.Find("#remove-push-device-8").GetAttribute("aria-label"), page.Find("#remove-push-device-9").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", "What is sent", "Assigned to me", "The rest of Activity")]
    [InlineData("ar", "ما يُرسَل", "المسندة إليّ", "بقية النشاط")]
    public void The_page_has_a_switch_for_each_topic_that_saves_at_once(string code, string heading, string first, string last)
    {
        UseLanguage(code);
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        Assert.Contains(heading, page.Find("#notice-choices").TextContent, StringComparison.Ordinal);
        Assert.Equal((first, last), (page.Find("label[for=push-choice-AssignedToMe]").TextContent.Trim(), page.Find("label[for=push-choice-RestOfActivity]").TextContent.Trim()));
        Assert.Equal([true, true, true, true, true, true, false], Enum.GetValues<NoticeTopic>().Select(topic => page.Find($"#push-choice-{topic}").HasAttribute("checked")));
        AssertFitsAPhone(page);
        Server.Answer<INoticeChoiceService, IReadOnlyList<NoticeChoiceView>>(service => service.GetAsync(default), NoticeChoiceView.ListOf([new NoticeChoice { PersonId = 1, Topic = NoticeTopic.Mentions, IsOn = false }], hasSlack: false));

        page.Find("#push-choice-Mentions").Change(false);

        NoticeChoiceForm sent = Assert.Single(Server.Sent<INoticeChoiceService, NoticeChoiceForm>(service => service.SetAsync(default!, default)));
        Assert.Equal((NoticeTopic.Mentions, false), (sent.Topic, sent.IsOn));
        Assert.False(page.Find("#push-choice-Mentions").HasAttribute("checked"));
    }

    [Theory]
    [InlineData("en", "A workspace admin turned push messages off for everyone. Your devices and choices are kept.")]
    [InlineData("ar", "أوقف مسؤول مساحة العمل الإشعارات الفورية للجميع. وتبقى أجهزتك واختياراتك محفوظة.")]
    public void While_an_admin_has_push_off_the_page_says_so_and_nothing_offers_to_turn_it_on(string code, string text)
    {
        UseLanguage(code);
        Push.Ability = PushAbility.Askable;
        AnswerWith(new PushSetup(KEY, false, [PHONE]) { IsOffForEveryone = true });

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Equal(text, page.Find("#push-off-for-everyone").TextContent);
        Assert.Empty(page.FindAll("#push-turn-on"));
        Assert.NotNull(page.Find("#push-choice-Mentions"));
        Assert.NotNull(page.Find("#push-device-8"));
        Assert.Empty(Render<InboxPage>().FindAll("#push-offer"));
    }

    [Fact]
    public void An_install_that_cannot_push_offers_no_choices()
    {
        UseLanguage("en");
        AnswerWith(new PushSetup(null, false, []));

        Assert.Empty(Render<NoticeChannelsPage>().FindAll("#notice-choices"));
    }

    [Fact]
    public async Task Opening_a_message_goes_to_its_item_in_the_page_that_is_open()
    {
        IRenderedComponent<PushKeeper> keeper = Render<PushKeeper>();

        await Push.OpenAsync("http://localhost/inbox?view=all&item=12");

        Assert.EndsWith("/inbox?view=all&item=12", Services.GetRequiredService<BunitNavigationManager>().Uri, StringComparison.Ordinal);
        await keeper.Instance.DisposeAsync();
        Assert.False(Push.IsWatched);
    }

    [Theory]
    [InlineData("en", "Notice channels")]
    [InlineData("ar", "قنوات الإشعارات")]
    public void The_settings_lead_to_the_page_and_signing_out_drops_the_registration(string code, string name)
    {
        UseLanguage(code);
        Push.Held = StubBrowserPush.REGISTRATION;
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        IElement link = RenderSignedIn<SettingsPage>(DefaultServerAnswers.ADMIN).Find("#settings-notice-channels");
        Assert.Equal((name, NoticeChannelsPage.ROUTE), (link.QuerySelector(".settings-card-name")!.TextContent, link.GetAttribute("href")));
        shell.Find("#account-menu").Click();

        shell.Find("#sign-out").Click();

        Assert.Null(Push.Held);
    }

    private int Renewals() => Server.CallsTo<IPushDeviceService>(service => service.RenewAsync(default!, default)).Count;

    private void AnswerWith(PushSetup setup) => Server.Answer<IPushDeviceService, PushSetup>(service => service.GetAsync(default), setup);

    private IReadOnlyList<PushDeviceForm> TurnedOn() => Server.Sent<IPushDeviceService, PushDeviceForm>(service => service.TurnOnAsync(default!, default));
}
