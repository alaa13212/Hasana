using AngleSharp.Dom;
using Bunit;
using Hasana.Application.DailyChecks;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class SlackTieScreenTests : LocalisedContextBase
{
    private static readonly DailyCheckSettings ON = new(true, true, [new DailyCheckView(4, "design-daily", new DailyCheckValues(new TimeOnly(13, 0), Language.ENGLISH, DailyCheckValues.FIRST_REASONS), false)], false);
    private static readonly PersonSummary HUDA = PersonSummary.Named(7, "Huda Karim");
    private static readonly PersonSummary OMAR = PersonSummary.Named(8, "Omar Salem");
    private static readonly SlackTieView HUDAS = new(21, "U1", "huda.k", HUDA.Id, HUDA.Name);
    private static readonly SlackTieView OMARS = new(22, "U2", "omar.s", OMAR.Id, OMAR.Name);
    private static readonly UnrecognisedSlackAccounts FOUND = new([new UnrecognisedSlackAccount("U1", "huda.k", HUDA), new UnrecognisedSlackAccount("U2", "omar.s", OMAR), new UnrecognisedSlackAccount("U3", "rami", null)], []);

    public SlackTieScreenTests()
    {
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), ON);
        Server.Answer<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), []);
        AnswerFound(FOUND);
    }

    [Theory]
    [InlineData("en", "huda.k Has the email of Huda Karim", "Accept that huda.k in Slack is Huda Karim", "Choose who rami in Slack is")]
    [InlineData("ar", "huda.k يحمل البريد الإلكتروني لـ Huda Karim", "قبول أن huda.k في Slack هو Huda Karim", "اختر من يكون rami في Slack")]
    public async Task One_suggestion_is_accepted_and_the_others_stay(string code, string row, string accept, string choose)
    {
        UseLanguage(code);
        AnswerTie(HUDAS);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.Equal(row, string.Join(' ', section.FindAll("#slack-account-U1 .list-col-grow > div > span").Select(WordsOf)));
        Assert.Equal(accept, Plain(section.Find("#accept-slack-tie-U1").GetAttribute("aria-label")!));
        Assert.Equal(choose, Plain(section.Find("#tie-slack-U3").GetAttribute("aria-label")!));
        Assert.Empty(section.FindAll("#accept-slack-tie-U3, #slack-tie-list"));
        AssertFitsAPhone(section);

        await section.Find("#accept-slack-tie-U1").ClickAsync();

        SlackTieForm sent = Assert.Single(Server.Sent<ISlackTieService, SlackTieForm>(service => service.TieAsync(default!, default)));
        Assert.Equal(("U1", HUDA.Id), (sent.AccountId, sent.PersonId));
        Assert.Contains("huda.k", section.Find("#slack-tie-21").TextContent, StringComparison.Ordinal);
        Assert.Equal(["slack-account-U2", "slack-account-U3"], AccountsOf(section));
        Assert.Single(Server.CallsTo<ISlackTieService>(service => service.FindUnrecognisedAsync(default)));
    }

    [Theory]
    [InlineData("en", "These suggestions no longer held and were left out: omar.s.")]
    [InlineData("ar", "لم تعد هذه الاقتراحات صحيحة فتُركت: omar.s.")]
    public async Task Accepting_all_sends_the_suggestions_shown_and_names_those_left_out(string code, string told)
    {
        UseLanguage(code);
        Server.Answer<ISlackTieService, AcceptedSlackTies>(service => service.AcceptAsync(default!, default), new AcceptedSlackTies([HUDAS], ["U2"]));
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        AnswerFound(FOUND with { Accounts = [FOUND.Accounts[2]] });

        await section.Find("#accept-slack-ties").ClickAsync();

        IReadOnlyList<SlackTieForm> sent = Assert.Single(Server.Sent<ISlackTieService, IReadOnlyList<SlackTieForm>>(service => service.AcceptAsync(default!, default)));
        Assert.Equal([("U1", HUDA.Id), ("U2", OMAR.Id)], sent.Select(form => (form.AccountId, form.PersonId)));
        Assert.Equal(told, WordsOf(section.Find("#slack-ties-left-out")));
        Assert.Equal(["slack-account-U3"], AccountsOf(section));
    }

    [Fact]
    public async Task A_person_is_picked_by_hand_and_is_suggested_for_no_other_account_then()
    {
        Server.Answer<ISlackTieService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleToTieAsync(default), [HUDA, OMAR]);
        AnswerTie(OMARS with { AccountId = "U3", AccountName = "rami" });
        IRenderedComponent<DailyChecksSection> section = RenderSection();

        await section.Find("#tie-slack-U3").ClickAsync();
        await section.Find("#tie-slack-U3-option-1").ClickAsync();

        SlackTieForm sent = Assert.Single(Server.Sent<ISlackTieService, SlackTieForm>(service => service.TieAsync(default!, default)));
        Assert.Equal(("U3", OMAR.Id), (sent.AccountId, sent.PersonId));
        Assert.Equal(["slack-account-U1", "slack-account-U2"], AccountsOf(section));
        Assert.Empty(section.FindAll("#accept-slack-tie-U2, #accept-slack-ties"));
    }

    [Theory]
    [InlineData("en", "Someone else in Hasana uses this Slack account.")]
    [InlineData("ar", "يستخدم شخص آخر في Hasana حساب Slack هذا.")]
    public async Task A_refused_tie_is_told_and_the_members_are_read_again(string code, string told)
    {
        UseLanguage(code);
        Server.Refuse<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.TieAsync(default!, default), Refusal.SlackAccountTaken);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        AnswerFound(FOUND with { Accounts = [FOUND.Accounts[1]] });

        await section.Find("#accept-slack-tie-U1").ClickAsync();

        Assert.Contains(told, section.Find("#slack-ties").TextContent, StringComparison.Ordinal);
        Assert.Equal(["slack-account-U2"], AccountsOf(section));
    }

    [Fact]
    public async Task A_tie_another_admin_made_first_shows_once_ones_own_is_refused()
    {
        Server.Refuse<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.TieAsync(default!, default), Refusal.SlackAccountTaken);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        AnswerTies(OMARS with { AccountId = "U1", AccountName = "huda.k" });

        await section.Find("#accept-slack-tie-U1").ClickAsync();

        Assert.Contains("huda.k", section.Find("#slack-tie-22").TextContent, StringComparison.Ordinal);
        Assert.Equal(["slack-account-U2", "slack-account-U3"], AccountsOf(section));
        Assert.NotNull(section.Find("#slack-ties .alert-error"));

        Server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.RemoveAsync(default, default), []);
        AnswerTies();
        await section.Find("#remove-slack-tie-22").ClickAsync();

        await section.WaitForAssertionAsync(() => Assert.Empty(section.FindAll("#slack-ties .alert-error")));
    }

    [Fact]
    public async Task Suggestions_left_out_are_named_though_a_tie_was_removed_meanwhile()
    {
        AnswerTies(OMARS with { AccountId = "U9" });
        Server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.RemoveAsync(default, default), []);
        AnswerFound(new UnrecognisedSlackAccounts([FOUND.Accounts[0], new UnrecognisedSlackAccount("U4", "sara", PersonSummary.Named(9, "Sara Nasser"))], []));
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        TaskCompletionSource<AcceptedSlackTies> accepting = Server.HoldNext<ISlackTieService, AcceptedSlackTies>(service => service.AcceptAsync(default!, default));
        Task accepted = section.Find("#accept-slack-ties").ClickAsync();
        AnswerTies();

        await section.Find("#remove-slack-tie-22").ClickAsync();
        accepting.SetResult(new AcceptedSlackTies([], ["U4"]));
        await accepted;

        await section.WaitForAssertionAsync(() => Assert.Contains("sara", section.Find("#slack-ties-left-out").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Refusal.SlackUnreachable, 1)]
    [InlineData(Refusal.UnknownSlackTie, 2)]
    public async Task A_refused_removal_reads_the_accounts_again_only_when_the_tie_is_gone(Refusal refusal, int reads)
    {
        AnswerTies(HUDAS);
        Server.Refuse<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.RemoveAsync(default, default), refusal);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        if (refusal == Refusal.UnknownSlackTie)
            AnswerTies();

        await section.Find("#remove-slack-tie-21").ClickAsync();

        await section.WaitForAssertionAsync(() => Assert.Equal(reads, Server.CallsTo<ISlackTieService>(service => service.FindUnrecognisedAsync(default)).Count));
    }

    [Fact]
    public async Task Suggestions_show_once_Slack_says_the_email_permission_was_added()
    {
        Server.Answer<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), [SlackPermissions.EMAILS]);
        AnswerFound(FOUND with { Accounts = [FOUND.Accounts[0] with { Suggestion = null }] });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.Empty(section.FindAll("#accept-slack-tie-U1"));
        Server.Answer<IDailyCheckService, IReadOnlyList<string>>(service => service.FindMissingPermissionsAsync(default), []);
        AnswerFound(FOUND);

        await section.Find("#daily-check-ask-again").ClickAsync();

        await section.WaitForElementAsync("#accept-slack-tie-U1");
    }

    [Theory]
    [InlineData("en", "Stop counting Huda Karim as huda.k in Slack")]
    [InlineData("ar", "إلغاء اعتبار Huda Karim هو huda.k في Slack")]
    public async Task A_tie_is_removed_and_its_account_is_unrecognised_again(string code, string remove)
    {
        UseLanguage(code);
        AnswerTies(HUDAS);
        Server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.RemoveAsync(default, default), []);
        AnswerFound(FOUND with { Accounts = [] });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.Equal(remove, Plain(section.Find("#remove-slack-tie-21").GetAttribute("aria-label")!));
        AnswerTies();
        AnswerFound(FOUND);

        await section.Find("#remove-slack-tie-21").ClickAsync();

        Assert.Equal([21], Server.Sent<ISlackTieService, long>(service => service.RemoveAsync(default, default)));
        Assert.Empty(section.FindAll("#slack-tie-list"));
        Assert.Contains("slack-account-U1", AccountsOf(section));
    }

    [Theory]
    [InlineData("en", "Hasana recognises every member of the channels.", "Slack did not show the members of sales-daily.")]
    [InlineData("ar", "يتعرّف Hasana على جميع أعضاء القنوات.", "لم يُظهر Slack أعضاء sales-daily.")]
    public async Task Everyone_is_called_recognised_only_when_every_channel_was_read(string code, string all, string unread)
    {
        UseLanguage(code);
        AnswerFound(new UnrecognisedSlackAccounts([], ["sales-daily"]));
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.StartsWith(unread, WordsOf(section.Find("#slack-channels-unread")), StringComparison.Ordinal);
        Assert.DoesNotContain(all, section.Markup, StringComparison.Ordinal);
        AnswerFound(new UnrecognisedSlackAccounts([], []));

        await section.Find("#find-slack-accounts-again").ClickAsync();

        Assert.Contains(all, section.Markup, StringComparison.Ordinal);
        Assert.Empty(section.FindAll("#slack-channels-unread, #find-slack-accounts-again"));
    }

    [Fact]
    public async Task Ties_show_while_Slack_does_not_answer_and_it_can_be_asked_again()
    {
        AnswerTies(HUDAS);
        Server.Refuse<ISlackTieService, UnrecognisedSlackAccounts>(service => service.FindUnrecognisedAsync(default), Refusal.SlackUnreachable);
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        Assert.NotNull(section.Find("#slack-tie-21"));
        Assert.Contains("Slack did not answer.", section.Find("#slack-ties").TextContent, StringComparison.Ordinal);
        AnswerFound(FOUND);

        await section.Find("#find-slack-accounts-again").ClickAsync();

        Assert.Equal(["slack-account-U2", "slack-account-U3"], AccountsOf(section));
    }

    [Fact]
    public void While_Daily_checks_are_off_only_the_ties_kept_show()
    {
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), ON with { IsOn = false });
        Assert.Empty(RenderSection().FindAll("#slack-ties"));
        AnswerTies(HUDAS);

        IRenderedComponent<DailyChecksSection> section = RenderSection();

        Assert.NotNull(section.Find("#remove-slack-tie-21"));
        Assert.Empty(section.FindAll("#unrecognised-slack-accounts"));
        Assert.Empty(Server.CallsTo<ISlackTieService>(service => service.FindUnrecognisedAsync(default)));
    }

    [Fact]
    public async Task The_members_are_asked_for_only_once_Daily_checks_were_turned_on()
    {
        Server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), ON with { IsOn = false });
        IRenderedComponent<DailyChecksSection> section = RenderSection();
        TaskCompletionSource<DailyCheckSettings> turning = Server.HoldNext<IDailyCheckService, DailyCheckSettings>(service => service.TurnAsync(default, default));

        Task turned = section.Find("#daily-checks-on").ChangeAsync(true);
        Assert.Empty(Server.CallsTo<ISlackTieService>(service => service.FindUnrecognisedAsync(default)));
        turning.SetResult(ON);
        await turned;

        await section.WaitForAssertionAsync(() => Assert.Equal(3, AccountsOf(section).Count));
    }

    private static IReadOnlyList<string> AccountsOf(IRenderedComponent<DailyChecksSection> section) => section.FindAll("#unrecognised-slack-accounts > li").Select(row => row.Id!).ToList();

    /// <summary>The words of <paramref name="element" /> with one space between them and without the marks that isolate names.</summary>
    private static string WordsOf(IElement element) => Plain(string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private IRenderedComponent<DailyChecksSection> RenderSection() => Render<DailyChecksSection>(parameters => parameters.Add(section => section.CanReplaceKeys, true));

    private void AnswerFound(UnrecognisedSlackAccounts found) => Server.Answer<ISlackTieService, UnrecognisedSlackAccounts>(service => service.FindUnrecognisedAsync(default), found);

    private void AnswerTies(params IReadOnlyList<SlackTieView> ties) => Server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.GetAsync(default), ties);

    private void AnswerTie(params IReadOnlyList<SlackTieView> ties) => Server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.TieAsync(default!, default), ties);
}
