using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.Slack;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SlackScreenTests : LocalisedContextBase
{
    private const string WORKSPACE = "Al Noor Studio";

    private static readonly SlackManifest MANIFEST = new("{ \"redirect_urls\": [\"https://hasana.example/notice-channels\"] }", "https://api.slack.com/apps?new_app=1&manifest_json=x");
    private static readonly SlackLinkView UNLINKED = new(WORKSPACE, SlackLinkState.None, null);

    [Theory]
    [InlineData("en", "Slack is not connected.", "Create the app in Slack", "Bot User OAuth Token", "Connect Slack", "Connected to the Slack workspace ")]
    [InlineData("ar", "Slack غير متصل.", "إنشاء التطبيق في Slack", "رمز Bot User OAuth Token", "ربط Slack", "متصل بمساحة عمل ")]
    public void An_admin_gets_the_manifest_and_connects_with_keys_that_are_forgotten(string code, string none, string create, string token, string connect, string connected)
    {
        UseLanguage(code);
        AnswerSettings(new SlackSettings(null, MANIFEST));
        IRenderedComponent<SlackPage> page = Render<SlackPage>();
        Assert.Equal(none, page.Find("#slack-status").TextContent);
        Assert.Equal((create, MANIFEST.CreateAddress), (page.Find("#slack-create-link").TextContent, page.Find("#slack-create-link").GetAttribute("href")));
        Assert.Equal(MANIFEST.Json, page.Find("#slack-manifest-json").TextContent);
        Assert.Equal((token, connect), (page.Find("label:has(#slack-bot-token) > .label, label[for=slack-bot-token]").TextContent.Trim(), page.Find("#slack-keys-form button[type=submit]").TextContent.Trim()));
        Assert.Equal(["password", "password"], page.FindAll("#slack-bot-token, #slack-client-secret").Select(field => field.GetAttribute("type")));
        Assert.Empty(page.FindAll("#slack-disconnect"));
        AssertFitsAPhone(page);
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.SaveKeysAsync(default!, default), Connected());

        Enter(page);

        SlackKeysForm sent = Assert.Single(Server.Sent<ISlackConnectionService, SlackKeysForm>(service => service.SaveKeysAsync(default!, default)));
        Assert.Equal(("xoxb-1", "1.2", "hush"), (sent.BotToken, sent.ClientId, sent.ClientSecret));
        Assert.StartsWith(connected, page.Find("#slack-status").TextContent, StringComparison.Ordinal);
        Assert.Contains(WORKSPACE, page.Find("#slack-status").TextContent, StringComparison.Ordinal);
        Assert.All(page.FindAll("#slack-bot-token, #slack-client-secret"), field => Assert.True(string.IsNullOrEmpty(field.GetAttribute("value"))));
    }

    [Theory]
    [InlineData("en", "Replace the keys")]
    [InlineData("ar", "استبدال المفاتيح")]
    public void Once_connected_the_keys_are_replaced_and_creating_the_app_is_folded_after_them(string code, string replace)
    {
        UseLanguage(code);
        AnswerSettings(Connected());

        IRenderedComponent<SlackPage> page = Render<SlackPage>();

        Assert.Equal(replace, page.Find("#slack-keys-form button[type=submit]").TextContent.Trim());
        Assert.NotNull(page.Find("#slack-keys ~ details#slack-create #slack-create-link:not(.btn-primary)"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Slack does not accept this bot token. Copy it again from OAuth & Permissions.")]
    [InlineData("ar", "لا يقبل Slack رمز الروبوت هذا. انسخه من جديد من OAuth & Permissions.")]
    public void Keys_Slack_refuses_are_told_and_what_was_typed_stays(string code, string told)
    {
        UseLanguage(code);
        AnswerSettings(new SlackSettings(null, MANIFEST));
        Server.Refuse<ISlackConnectionService, SlackSettings>(service => service.SaveKeysAsync(default!, default), Refusal.SlackTokenRefused);
        IRenderedComponent<SlackPage> page = Render<SlackPage>();

        Enter(page);

        Assert.Contains(told, page.Find("#slack-keys-form").TextContent, StringComparison.Ordinal);
        Assert.Equal("1.2", page.Find("#slack-client-id").GetAttribute("value"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_page_says_why_nothing_is_sent_for_every_problem(string code)
    {
        UseLanguage(code);
        string[] told = Enum.GetValues<SlackProblem>().Select(problem =>
        {
            AnswerSettings(Connected(problem));
            return Render<SlackPage>().Find("#slack-problem").TextContent;
        }).ToArray();

        Assert.Equal(told.Length, told.Distinct().Count());
        Assert.All(told, words => Assert.DoesNotContain("SlackProblem", words, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Disconnect Slack?")]
    [InlineData("ar", "قطع الاتصال مع Slack؟")]
    public void Slack_is_disconnected_once_confirmed(string code, string asked)
    {
        UseLanguage(code);
        AnswerSettings(Connected());
        Server.Answer<ISlackConnectionService, SlackSettings>(service => service.DisconnectAsync(default), new SlackSettings(null, MANIFEST));
        IRenderedComponent<SlackPage> page = Render<SlackPage>();
        Assert.Contains(asked, page.Find("#slack-disconnect-dialog").TextContent, StringComparison.Ordinal);

        page.Find("#slack-disconnect-confirm").Click();

        Assert.Empty(page.FindAll("#slack-disconnect"));
    }

    [Theory]
    [InlineData("en", "Slack needs Hasana to have an https address. Whoever runs Hasana has to set it first.")]
    [InlineData("ar", "يحتاج Slack إلى أن يكون لـ Hasana عنوان يبدأ بـ https. على من يشغّل Hasana أن يضبطه أولًا.")]
    public void Without_an_https_address_the_page_says_so_and_takes_no_keys(string code, string told)
    {
        UseLanguage(code);
        AnswerSettings(new SlackSettings(null, null));

        IRenderedComponent<SlackPage> page = Render<SlackPage>();

        Assert.Equal(told, page.Find("#slack-needs-https").TextContent);
        Assert.Empty(page.FindAll("#slack-keys-form, #slack-create-link"));
    }

    [Fact]
    public void Nothing_tells_a_person_of_Slack_while_it_is_not_connected()
    {
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Empty(page.FindAll("#slack-link, .choice-grid"));
        Assert.NotNull(page.Find("#push-choice-Mentions"));
    }

    [Theory]
    [InlineData("en", "Connect Slack", "Your messages go to you in ")]
    [InlineData("ar", "ربط Slack", "تصلك رسائلك في ")]
    public void A_person_connects_by_signing_in_with_Slack_which_sends_them_back_linked(string code, string connect, string linked)
    {
        UseLanguage(code);
        AnswerLink(UNLINKED);
        Server.Answer<ISlackLinkService, SlackSignIn>(service => service.StartAsync(default), new SlackSignIn("https://slack.com/openid/connect/authorize?x=1"));
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        Assert.Equal(connect, page.Find("#slack-connect").TextContent.Trim());
        Assert.Contains(WORKSPACE, page.Find("#slack-state").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
        page.Find("#slack-connect").Click();
        Assert.Equal("https://slack.com/openid/connect/authorize?x=1", navigation.History.First().Uri);

        Server.Answer<ISlackLinkService, SlackLinkView>(service => service.CompleteAsync(default!, default), UNLINKED with { State = SlackLinkState.Linked });
        IRenderedComponent<NoticeChannelsPage> back = ComeBack("?code=c0de&state=st8");

        SlackSignInAnswer sent = Assert.Single(Server.Sent<ISlackLinkService, SlackSignInAnswer>(service => service.CompleteAsync(default!, default)));
        Assert.Equal(("c0de", "st8"), (sent.Code, sent.State));
        Assert.StartsWith(linked, back.Find("#slack-state").TextContent, StringComparison.Ordinal);
        Assert.Empty(back.FindAll("#slack-connect"));
        Assert.EndsWith(NoticeChannelsPage.ROUTE, navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Someone else in Hasana uses this Slack account.")]
    [InlineData("ar", "يستخدم شخص آخر في Hasana حساب Slack هذا.")]
    public void An_account_someone_else_uses_is_told(string code, string told)
    {
        UseLanguage(code);
        AnswerLink(UNLINKED);
        Server.Refuse<ISlackLinkService, SlackLinkView>(service => service.CompleteAsync(default!, default), Refusal.SlackAccountTaken);

        IRenderedComponent<NoticeChannelsPage> page = ComeBack("?code=c0de&state=st8");

        Assert.Contains(told, page.Find("#slack-link [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("#slack-connect"));
    }

    [Theory]
    [InlineData("en", "Slack is not connected any more.")]
    [InlineData("ar", "لم يعد Slack متصلًا.")]
    public void Someone_who_comes_back_after_Slack_was_disconnected_is_told(string code, string told)
    {
        UseLanguage(code);
        AnswerLink(SlackLinkView.NOT_CONNECTED);
        Server.Refuse<ISlackLinkService, SlackLinkView>(service => service.CompleteAsync(default!, default), Refusal.SlackNotConnected);

        IRenderedComponent<NoticeChannelsPage> page = ComeBack("?code=c0de&state=st8");

        Assert.Contains(told, page.Find("#slack-link [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#slack-connect, #slack-state"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Choices_that_cannot_be_read_say_so_without_push_too(string code)
    {
        UseLanguage(code);
        Server.Answer<IPushDeviceService, PushSetup>(service => service.GetAsync(default), new PushSetup(null, false, []));
        Server.Refuse<INoticeChoiceService, IReadOnlyList<NoticeChoiceView>>(service => service.GetAsync(default), Refusal.UnknownPerson);

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.NotEmpty(page.Find("#notice-choices [role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_sign_in_the_person_cancelled_changes_nothing()
    {
        AnswerLink(UNLINKED);

        IRenderedComponent<NoticeChannelsPage> page = ComeBack("?error=access_denied&state=st8");

        Assert.NotNull(page.Find("#slack-connect"));
        Assert.Empty(Server.CallsTo<ISlackLinkService>(service => service.CompleteAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", SlackObstacle.NotWorking, "Slack is not working now, so no messages arrive there. The workspace admins were told.")]
    [InlineData("ar", SlackObstacle.NotWorking, "لا يعمل Slack الآن، فلا تصل الرسائل فيه. وقد أُبلغ مسؤولو مساحة العمل.")]
    [InlineData("en", SlackObstacle.TurnedOff, "A workspace admin turned Slack messages off for everyone. Your link and choices are kept.")]
    [InlineData("ar", SlackObstacle.TurnedOff, "أوقف مسؤول مساحة العمل رسائل Slack للجميع. ويبقى ربط حسابك واختياراتك محفوظة.")]
    [InlineData("en", SlackObstacle.NeedsHttps, "Linking Slack needs Hasana to have an https address. Whoever runs Hasana has to set it first.")]
    [InlineData("ar", SlackObstacle.NeedsHttps, "يحتاج ربط Slack إلى أن يكون لـ Hasana عنوان يبدأ بـ https. على من يشغّل Hasana أن يضبطه أولًا.")]
    public void What_keeps_messages_from_everyone_is_told_in_place_of_messages_arriving(string code, SlackObstacle obstacle, string told)
    {
        UseLanguage(code);
        AnswerLink(UNLINKED with { State = SlackLinkState.Linked, Obstacle = obstacle });

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Equal(told, page.Find("#slack-obstacle").TextContent);
        Assert.Empty(page.FindAll("#slack-connect, #slack-state"));
        Assert.NotNull(page.Find("#slack-unlink"));
    }

    [Theory]
    [InlineData("en", "Slack refuses messages to your account in ", "Connect again")]
    [InlineData("ar", "يرفض Slack إرسال الرسائل إلى حسابك في ", "الربط من جديد")]
    public void A_refused_link_offers_to_connect_again_or_to_stop(string code, string told, string again)
    {
        UseLanguage(code);
        AnswerLink(UNLINKED with { State = SlackLinkState.Refused });
        Server.Answer<ISlackLinkService, SlackLinkView>(service => service.RemoveAsync(default), UNLINKED);
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        Assert.StartsWith(told, page.Find("#slack-state").TextContent, StringComparison.Ordinal);
        Assert.Equal(again, page.Find("#slack-connect").TextContent.Trim());

        page.Find("#slack-unlink").Click();

        Assert.Empty(page.FindAll("#slack-unlink"));
    }

    [Theory]
    [InlineData("en", "Push", "Mentions of you, or of a team you lead or dispatch for: Slack")]
    [InlineData("ar", "الفورية", "ذكرك، أو ذكر فريق تقوده أو توزّع طلباته: Slack")]
    public void Once_Slack_is_connected_each_topic_has_a_switch_for_each_channel(string code, string push, string named)
    {
        UseLanguage(code);
        Server.Answer<INoticeChoiceService, IReadOnlyList<NoticeChoiceView>>(service => service.GetAsync(default), NoticeChoiceView.ListOf([], hasSlack: true));
        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();
        Assert.Equal([push, "Slack"], page.FindAll(".choice-grid th[scope=col]").Select(heading => heading.TextContent));
        Assert.Equal(named, page.Find("label[for=slack-choice-Mentions]").TextContent.Trim());
        Assert.Equal([true, true, true, true, true, false], Enum.GetValues<NoticeTopic>().Select(topic => page.Find($"#slack-choice-{topic}").HasAttribute("checked")));
        AssertFitsAPhone(page);

        page.Find("#slack-choice-Mentions").Change(false);

        NoticeChoiceForm sent = Assert.Single(Server.Sent<INoticeChoiceService, NoticeChoiceForm>(service => service.SetAsync(default!, default)));
        Assert.Equal((NoticeChannel.Slack, NoticeTopic.Mentions, false), (sent.Channel, sent.Topic, sent.IsOn));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_install_without_push_shows_the_choices_for_Slack_alone(string code)
    {
        UseLanguage(code);
        Server.Answer<IPushDeviceService, PushSetup>(service => service.GetAsync(default), new PushSetup(null, false, []));
        Server.Answer<INoticeChoiceService, IReadOnlyList<NoticeChoiceView>>(service => service.GetAsync(default), NoticeChoiceView.ListOf([], hasSlack: true));

        IRenderedComponent<NoticeChannelsPage> page = Render<NoticeChannelsPage>();

        Assert.Empty(page.FindAll(".choice-grid, #push-choice-Mentions"));
        Assert.NotNull(page.Find("#slack-choice-Mentions"));
    }

    [Theory]
    [InlineData("en", "Slack messages", "Names of private work in Slack")]
    [InlineData("ar", "رسائل Slack", "أسماء الأعمال الخاصة في Slack")]
    public void Slack_for_everyone_and_the_names_of_private_work_are_settings_the_form_sends(string code, string messages, string names)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Settings();
        Assert.Equal((messages, names), (page.Find("label[for=slack-on]").TextContent.Trim(), page.Find("label[for=slack-private-names]").TextContent.Trim()));
        Assert.Equal((true, false), (page.Find("#slack-on").HasAttribute("checked"), page.Find("#slack-private-names").HasAttribute("checked")));

        page.Find("#slack-on").Change(false);
        page.Find("#slack-private-names").Change(true);
        page.Find("form").Submit();

        OrganisationSettingsForm sent = Assert.Single(Server.Sent<IOrganisationSettingsService, OrganisationSettingsForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal((false, true), (sent.IsSlackOn, sent.CanSlackNamePrivateWork));
    }

    [Theory]
    [InlineData("en", "Slack keys", "Keys entered", "Names of private work in Slack", "On")]
    [InlineData("ar", "مفاتيح Slack", "تم إدخال المفتاحين", "أسماء الأعمال الخاصة في Slack", "قيد التشغيل")]
    public void The_change_list_names_the_Slack_settings(string code, string keys, string entered, string names, string on)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.SlackConnection, From = [nameof(RecordedKeys.None)], To = [nameof(RecordedKeys.Set)], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED },
            new SettingChange { Setting = OrganisationSetting.SlackPrivateNames, From = ["False"], To = ["True"], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED },
        ]);

        string list = Settings().Find("#change-list").TextContent;

        Assert.All([keys, entered, names, on], words => Assert.Contains(words, list, StringComparison.Ordinal));
    }

    private static SlackSettings Connected(SlackProblem? problem = null) => new(new ConnectedSlack(WORKSPACE, "1.2", problem), MANIFEST);

    private static void Enter(IRenderedComponent<SlackPage> page)
    {
        page.Find("#slack-bot-token").Change("xoxb-1");
        page.Find("#slack-client-id").Change("1.2");
        page.Find("#slack-client-secret").Change("hush");
        page.Find("#slack-keys-form").Submit();
    }

    private void AnswerSettings(SlackSettings settings) => Server.Answer<ISlackConnectionService, SlackSettings>(service => service.GetSettingsAsync(default), settings);

    private void AnswerLink(SlackLinkView link) => Server.Answer<ISlackLinkService, SlackLinkView>(service => service.GetAsync(default), link);

    /// <summary>Opens the page as Slack sends the browser back to it, with <paramref name="query" />.</summary>
    private IRenderedComponent<NoticeChannelsPage> ComeBack(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(NoticeChannelsPage.ROUTE + query);
        return Render<NoticeChannelsPage>();
    }

    private IRenderedComponent<OrganisationSettingsPage> Settings() => Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
