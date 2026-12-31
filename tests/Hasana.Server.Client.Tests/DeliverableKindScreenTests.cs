using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class DeliverableKindScreenTests : LocalisedContextBase
{
    private const long TEAM = 2;
    private const string FIGMA = "https://www.figma.com/file/abc/hero";
    private const string PULL_URL = "https://github.com/alnoor/site/pull/7";

    private static readonly DeliverableKindView LINK = Kind(11, string.Empty) with { IsBuiltIn = true };
    private static readonly DeliverableKindView FIGMA_KIND = Kind(12, "Figma file") with { Icon = DeliverableIcon.Design, LinkHost = "figma.com" };
    private static readonly DeliverableKindView DECK = Kind(13, "Brand deck") with { Carries = DeliverableCarries.File, Icon = DeliverableIcon.File };

    private static readonly DeliverableKindView PULL = Kind(14, "GitHub pull request") with { IsBuiltIn = true, Carries = DeliverableCarries.PullRequest, Icon = DeliverableIcon.PullRequest };

    private readonly List<ReviewTypeForm> _savedTypes = [];

    [Theory]
    [InlineData("en", "Deliverable kinds", "From Studio", "Turned off")]
    [InlineData("ar", "أنواع المُخرَجات", "من Studio", "متوقف")]
    public void A_lead_adds_and_changes_kinds_and_sees_inherited_ones_read_only(string code, string heading, string from, string off)
    {
        UseLanguage(code);
        List<DeliverableKindForm> saved = [];
        IRenderedComponent<DeliverableKindsSection> section = Render<DeliverableKindsSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Kinds, new[] { LINK, FIGMA_KIND with { IsOffered = false }, DECK with { TeamId = 1, TeamName = "Studio" } })
            .Add(component => component.Save, form =>
            {
                saved.Add(form);
                return Task.CompletedTask;
            }));

        Assert.Equal(heading, section.Find("h2").TextContent);
        Assert.NotNull(section.Find("#edit-deliverable-kind-11"));
        Assert.Empty(section.FindAll("#edit-deliverable-kind-13"));
        Assert.Equal(from, section.Find("#deliverable-kind-13 .text-muted:last-child").TextContent.Trim());
        Assert.Contains(off, section.Find("#deliverable-kind-12").TextContent);
        Assert.Empty(section.FindAll("#deliverable-kind-11-fields-carries"));
        Assert.Empty(section.FindAll("#deliverable-kind-12-fields-carries"));

        section.Find("#new-deliverable-kind-fields-name").Change("Loom video");
        section.Find("#new-deliverable-kind-fields-host").Change("loom.com");
        section.Find("#new-deliverable-kind-fields-icon").Change(((int)DeliverableIcon.Video).ToString());
        section.Find("#new-deliverable-kind-form").Submit();

        DeliverableKindForm sent = Assert.Single(saved);
        Assert.Equal((TEAM, (long?)null, "Loom video", "loom.com", DeliverableIcon.Video, true), (sent.TeamId, sent.Id, sent.Name, sent.LinkHost, sent.Icon, sent.IsOffered));
        AssertFitsAPhone(section);
    }

    [Theory]
    [InlineData("en", "This kind comes from Studio.")]
    [InlineData("ar", "هذا النوع من Studio.")]
    public void A_lead_changes_an_inherited_built_in_kind_for_their_own_team(string code, string hint)
    {
        UseLanguage(code);
        List<DeliverableKindForm> saved = [];
        DeliverableKindView inherited = LINK with { TeamId = 1, TeamName = "Studio", OwnId = 21 };
        IRenderedComponent<DeliverableKindsSection> section = Render<DeliverableKindsSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Kinds, new[] { inherited })
            .Add(component => component.Save, form =>
            {
                saved.Add(form);
                return Task.CompletedTask;
            }));

        Assert.StartsWith(hint, section.Find("#deliverable-kind-21-inherited").TextContent.Replace("\u2068", "").Replace("\u2069", ""));
        section.Find("#deliverable-kind-21-fields-offered").Change(false);
        section.Find("#edit-deliverable-kind-21-form").Submit();

        DeliverableKindForm sent = Assert.Single(saved);
        Assert.Equal((21L, TEAM, false), (sent.Id, sent.TeamId, sent.IsOffered));
        DeliverableKindView own = inherited.With(sent);
        Assert.Equal((21L, TEAM, null, false), (own.Id, own.TeamId, own.OwnId, own.IsOffered));
    }

    [Theory]
    [InlineData("en", true, "Use the upper team’s again", "Use the upper team’s again: Web page")]
    [InlineData("ar", true, "استخدم نوع الفريق الأعلى من جديد", "استخدم نوع الفريق الأعلى من جديد: Web page")]
    [InlineData("en", false, "Use Hasana’s default again", "Use Hasana’s default again: Web page")]
    [InlineData("ar", false, "استخدم نوع Hasana الافتراضي من جديد", "استخدم نوع Hasana الافتراضي من جديد: Web page")]
    public async Task A_lead_gives_up_the_teams_own_version_of_a_built_in_kind(string code, bool hasTeamAbove, string text, string name)
    {
        UseLanguage(code);
        DeliverableKindView own = LINK with { Name = "Web page", IsSetByTeam = true };
        DeliverableKindView next = hasTeamAbove ? Kind(1, "Site") with { IsBuiltIn = true, IsSetByTeam = true, TeamId = 1, TeamName = "Studio", OwnId = 31 } : Kind(31, string.Empty) with { IsBuiltIn = true };
        bool isFollowing = false;
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            teamId => new TeamPolicies(teamId, false, false, 2, [], [], [Check(isFollowing ? next.Id : own.Id)], [isFollowing ? next : own]) { HasTeamAbove = hasTeamAbove });
        Server.Answer<ITeamService, long>(service => service.FollowUpperDeliverableKindAsync(0, 0, default), _ => isFollowing = true);
        Server.Answer<ITeamService>(service => service.SaveReviewTypeAsync(default!, default));
        IRenderedComponent<TeamPoliciesPane> pane = Render<TeamPoliciesPane>(parameters => parameters.Add(component => component.TeamId, TEAM).Add(component => component.CanEdit, true));
        IElement button = pane.WaitForElement("#follow-deliverable-kind-11");
        Assert.Equal((text, name), (button.TextContent.Trim(), button.GetAttribute("aria-label")!.Replace("\u2068", "").Replace("\u2069", "")));
        Assert.Contains("Web page", pane.Find("#follow-deliverable-kind-11-dialog p").TextContent);
        AssertFitsAPhone(pane);

        await pane.Find("#new-review-type-fields-name").ChangeAsync("Draft");

        await pane.Find("#follow-deliverable-kind-11-confirm").ClickAsync();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("#deliverable-kind-31")));
        Assert.Empty(pane.FindAll("[id^=follow-deliverable-kind]"));
        RecordedCall call = Assert.Single(Server.CallsTo<ITeamService>(service => service.FollowUpperDeliverableKindAsync(0, 0, default)));
        Assert.Equal((TEAM, 11L), (call.Argument<long>(), call.Argument<long>(1)));
        Assert.Equal("Draft", pane.Find("#new-review-type-fields-name").GetAttribute("value"));
        await pane.Find("#edit-review-type-7-form").SubmitAsync();
        Assert.Equal(next.Id, Assert.Single(Server.CallsTo<ITeamService>(service => service.SaveReviewTypeAsync(default!, default))).Argument<ReviewTypeForm>().DeliverableKindId);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Only_a_lead_sees_the_offer_and_only_on_a_built_in_kind_the_team_saved_itself(string code)
    {
        UseLanguage(code);
        DeliverableKindView own = LINK with { IsSetByTeam = true };
        DeliverableKindView[] others = [Kind(16, string.Empty) with { IsBuiltIn = true }, own with { Id = 17, TeamId = 1, TeamName = "Studio", OwnId = 18 }, FIGMA_KIND with { IsSetByTeam = true }];

        Assert.Empty(Section(true, others).FindAll("[id^=follow-deliverable-kind]"));
        Assert.Empty(Section(false, own).FindAll("[id^=follow-deliverable-kind]"));
        Assert.NotNull(Section(true, own).Find("#follow-deliverable-kind-11"));

        IRenderedComponent<DeliverableKindsSection> Section(bool canEdit, params DeliverableKindView[] kinds) => Render<DeliverableKindsSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM).Add(component => component.CanEdit, canEdit).Add(component => component.Kinds, kinds));
    }

    [Theory]
    [InlineData("en", Refusal.InvalidLinkHost, "Enter a website such as figma.com")]
    [InlineData("ar", Refusal.InvalidLinkHost, "أدخل موقعًا مثل figma.com")]
    [InlineData("en", Refusal.DuplicateDeliverableKindName, "The team already has a kind of deliverable with that name.")]
    [InlineData("ar", Refusal.DuplicateDeliverableKindName, "لدى الفريق نوع مخرجات بهذا الاسم بالفعل.")]
    public void An_inherited_kind_the_server_refuses_to_save_opens_again_with_its_answers_and_the_reason(string code, Refusal refusal, string reason)
    {
        UseLanguage(code);
        DeliverableKindView inherited = LINK with { TeamId = 1, TeamName = "Studio", OwnId = 21 };
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default), teamId => new TeamPolicies(teamId, false, false, 2, [], [], [], [inherited]));
        TaskCompletionSource<object?> saving = Server.Hold<ITeamService>(service => service.SaveDeliverableKindAsync(default!, default));
        IRenderedComponent<TeamPoliciesPane> pane = Render<TeamPoliciesPane>(parameters => parameters.Add(component => component.TeamId, TEAM).Add(component => component.CanEdit, true));
        pane.Find("#deliverable-kind-21-fields-name").Change("Web page");
        pane.Find("#deliverable-kind-21-fields-host").Change("example.com");

        pane.Find("#edit-deliverable-kind-21-form").Submit();

        pane.WaitForAssertion(() => Assert.Contains("Web page", pane.Find("#deliverable-kind-21 .font-medium").TextContent));
        saving.SetException(new RefusedException(refusal));
        pane.WaitForAssertion(() => Assert.Contains(reason, pane.Find("#edit-deliverable-kind-21-form").TextContent));
        pane.Find("#edit-deliverable-kind-21").TriggerEvent("onclose", EventArgs.Empty);
        Assert.Contains(reason, pane.Find("#edit-deliverable-kind-21-form").TextContent);
        Assert.Equal("Web page", pane.Find("#deliverable-kind-21-fields-name").GetAttribute("value"));
        Assert.DoesNotContain("Web page", pane.Find("#deliverable-kind-21 .font-medium").TextContent);
        StubBrowserElements elements = (StubBrowserElements)Services.GetRequiredService<IBrowserElements>();
        Assert.Equal("edit-deliverable-kind-21", Assert.Single(elements.OpenedDialogs));
    }

    [Theory]
    [InlineData("en", "Link", "GitHub pull request")]
    [InlineData("ar", "رابط", "طلب دمج على GitHub")]
    public void A_built_in_kind_shows_Hasanas_name_in_the_language_until_its_team_renames_it(string code, string link, string pull)
    {
        UseLanguage(code);
        DeliverableKindView pullKind = Kind(14, string.Empty) with { Carries = DeliverableCarries.PullRequest, Icon = DeliverableIcon.PullRequest, IsBuiltIn = true, IsOffered = false };
        IRenderedComponent<DeliverableKindsSection> section = Render<DeliverableKindsSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Kinds, new[] { LINK, pullKind, Kind(15, "Web page") with { IsBuiltIn = true } }));

        Assert.Contains(link, section.Find("#deliverable-kind-11").TextContent);
        Assert.Contains(pull, section.Find("#deliverable-kind-14").TextContent);
        Assert.Contains("Web page", section.Find("#deliverable-kind-15").TextContent);
        Assert.DoesNotContain(link, section.Find("#deliverable-kind-15 .font-medium").TextContent);
        Assert.Equal(string.Empty, section.Find("#deliverable-kind-11-fields-name").GetAttribute("value") ?? string.Empty);
        Assert.Contains($" {link}.", section.Find("#deliverable-kind-11-fields-name").ParentElement!.TextContent);

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(LINK, FIGMA)));
        review.WaitForAssertion(() => Assert.NotNull(review.Find("#deliverable-kind-5")));
        Assert.Equal(link, review.Find("#deliverable-kind-5-link").TextContent.Trim());
    }

    [Fact]
    public void Every_deliverable_icon_is_drawn()
    {
        Assert.All(Enum.GetValues<DeliverableIcon>(), icon => Assert.True(Enum.IsDefined(icon.ToIconName())));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_file_kind_takes_no_link_host_and_a_kind_may_be_turned_off(string code)
    {
        UseLanguage(code);
        List<DeliverableKindForm> saved = [];
        IRenderedComponent<DeliverableKindsSection> section = Render<DeliverableKindsSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Kinds, new[] { DECK })
            .Add(component => component.Save, form =>
            {
                saved.Add(form);
                return Task.CompletedTask;
            }));

        Assert.Empty(section.FindAll("#deliverable-kind-13-fields-host"));
        section.Find("#deliverable-kind-13-fields-offered").Change(false);
        section.Find("#edit-deliverable-kind-13-form").Submit();

        DeliverableKindForm sent = Assert.Single(saved);
        Assert.Equal((13L, false), (sent.Id, sent.IsOffered));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_request_form_offers_the_kinds_and_asks_for_the_link_of_the_one_picked(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RequestApproval> ask = Ask(LINK, FIGMA_KIND, DECK);

        Assert.Empty(ask.FindAll("#review-link-0"));
        Assert.Equal(["Other work", "Link", "Figma file", "Brand deck"], ask.FindAll("#review-kind-0 option").Select(option => option.TextContent.Trim()).Select(Plain).ToArray());
        ask.Find("#review-kind-0").Change("2");

        Assert.Contains("figma.com", ask.Find("#review-link-0").ParentElement!.TextContent);
        ask.Find("#review-link-0").Change(FIGMA);
        ask.Pick("review-reviewers-0", 0);
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal((FIGMA_KIND.Id, FIGMA), (sent.KindId, sent.Link));
        AssertFitsAPhone(ask);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_file_kind_asks_for_no_link_and_leaving_a_kind_clears_the_link(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RequestApproval> ask = Ask(LINK, DECK);

        ask.Find("#review-kind-0").Change("1");
        ask.Find("#review-link-0").Change(FIGMA);
        ask.Find("#review-kind-0").Change("2");

        Assert.Empty(ask.FindAll("#review-link-0"));
        Assert.NotNull(ask.Find("#review-file-hint-0"));
        ask.Pick("review-reviewers-0", 0);
        ask.Find("#request-approval-form").Submit();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal((DECK.Id, string.Empty), (sent.KindId, sent.Link));
    }

    [Theory]
    [InlineData("en", "Files", "No file yet.")]
    [InlineData("ar", "الملفات", "لا يوجد ملف بعد.")]
    public void A_file_kind_takes_its_files_with_the_request_and_warns_while_there_are_none(string code, string label, string warning)
    {
        UseLanguage(code);
        StubBrowserFiles files = new();
        Services.AddSingleton<IBrowserFiles>(files);
        IRenderedComponent<RequestApproval> ask = Ask(LINK, DECK);
        ask.Find("#review-kind-0").Change("2");
        Assert.Equal(label, ask.Find("#review-files-0").GetAttribute("aria-label"));
        Assert.StartsWith(warning, ask.Find("#review-file-hint-0").TextContent, StringComparison.Ordinal);
        ask.Pick("review-reviewers-0", 0);
        TaskCompletionSource gate = new();
        files.Gate = gate.Task;
        files.Answer.AddRange([new SentFile("deck.pdf", 3, 71), new SentFile("notes.pdf", 3, 72), new SentFile("cover.pdf", 3, 73)]);

        ask.Find("#review-file-0-attach-file").Change("deck.pdf");
        ask.Find("#request-approval-form").Submit();
        Assert.NotEmpty(ask.FindAll("#review-files-0-refusal"));
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)));
        gate.SetResult();
        ask.WaitForAssertion(() => Assert.Equal(3, ask.FindAll("#review-file-0-files > li").Count));
        Assert.Contains("isForReviewRequest=true", Assert.Single(files.Sent).Address, StringComparison.Ordinal);
        Assert.Empty(ask.FindAll("#review-file-hint-0, #review-files-0-refusal"));
        AssertFitsAPhone(ask);
        ask.Find("#drop-review-file-0-file-72").Click();
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal([71, 73], sent.Files.Select(file => file.AttachmentId));
    }

    [Fact]
    public void Files_of_a_deliverable_go_with_its_kind()
    {
        StubBrowserFiles files = new();
        Services.AddSingleton<IBrowserFiles>(files);
        files.Answer.Add(new SentFile("deck.pdf", 3, 71));
        IRenderedComponent<RequestApproval> ask = Ask(LINK, DECK);
        ask.Find("#review-kind-0").Change("2");
        ask.Find("#review-file-0-attach-file").Change("deck.pdf");
        Assert.Single(ask.FindAll("#review-file-0-files > li"));

        ask.Find("#review-kind-0").Change("0");
        ask.Pick("review-reviewers-0", 0);
        ask.Find("#request-approval-form").Submit();

        Assert.Empty(Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables).Files);
    }

    [Fact]
    public void An_upload_for_an_earlier_kind_neither_holds_the_request_up_nor_ends_the_wait_for_a_later_one()
    {
        StubBrowserFiles files = new();
        Services.AddSingleton<IBrowserFiles>(files);
        IRenderedComponent<RequestApproval> ask = Ask(LINK, DECK);
        ask.Pick("review-reviewers-0", 0);
        TaskCompletionSource earlier = SendDeck();
        ask.Find("#review-kind-0").Change("0");
        TaskCompletionSource later = SendDeck();
        files.Answer.Add(new SentFile("old.pdf", 3, 71));

        earlier.SetResult();
        ask.Find("#request-approval-form").Submit();
        Assert.NotEmpty(ask.FindAll("#review-files-0-refusal"));
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)));

        files.Answer[0] = new SentFile("deck.pdf", 3, 72);
        later.SetResult();
        ask.WaitForElement("#review-file-0-file-72");
        ask.Find("#request-approval-form").Submit();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal([72L], sent.Files.Select(file => file.AttachmentId));

        TaskCompletionSource SendDeck()
        {
            TaskCompletionSource gate = new();
            files.Gate = gate.Task;
            ask.Find("#review-kind-0").Change("2");
            ask.Find("#review-file-0-attach-file").Change("deck.pdf");
            return gate;
        }
    }

    [Fact]
    public void Uploads_that_set_off_before_and_after_a_look_at_another_request_are_both_waited_for()
    {
        StubBrowserFiles files = new();
        Services.AddSingleton<IBrowserFiles>(files);
        IRenderedComponent<RequestApproval> ask = Ask(LINK, DECK);
        ask.Pick("review-reviewers-0", 0);
        ask.Find("#review-kind-0").Change("2");
        TaskCompletionSource first = new();
        files.Gate = first.Task;
        ask.Find("#review-file-0-attach-file").Change("first.pdf");
        ask.Find("#review-kind-DecisionRequest").Change(true);
        ask.Find("#review-kind-WorkReview").Change(true);
        TaskCompletionSource second = new();
        files.Gate = second.Task;
        ask.Find("#review-file-0-attach-file").Change("second.pdf");
        files.Answer.Add(new SentFile("first.pdf", 3, 71));

        first.SetResult();
        ask.WaitForElement("#review-file-0-file-71");
        ask.Find("#request-approval-form").Submit();
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)));

        files.Answer[0] = new SentFile("second.pdf", 3, 72);
        second.SetResult();
        ask.WaitForElement("#review-file-0-file-72");
        ask.Find("#request-approval-form").Submit();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal([71L, 72L], sent.Files.Select(file => file.AttachmentId));
    }

    [Fact]
    public void A_request_without_kinds_offers_no_kind_picker()
    {
        UseLanguage("en");

        IRenderedComponent<RequestApproval> ask = Ask();

        Assert.Empty(ask.FindAll("#review-kind-0"));
        Assert.Empty(ask.FindAll("#review-link-0"));
        Assert.NotNull(ask.Find("#review-reviewers-0"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_Review_type_starts_its_deliverable_with_the_kind_it_preselects(string code)
    {
        UseLanguage(code);
        OfferedReviewType artCheck = new(8, ReviewKind.WorkReview, "Art check", null, 2, null, new DateOnly(2026, 12, 18), ApprovalRule.AnyOne, null, false, false, FIGMA_KIND.Id);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [artCheck], [LINK, FIGMA_KIND]));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));
        ask.WaitForAssertion(() => Assert.NotNull(ask.Find("#ask-type-8")));

        ask.Find("#ask-type-8").Click();
        ask.Find("#review-link-0").Change(FIGMA);
        ask.Pick("review-reviewers-0", 0);
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal((8L, FIGMA_KIND.Id, FIGMA), (sent.TypeId, sent.KindId, sent.Link));
    }

    [Theory]
    [InlineData("en", "GitHub decides")]
    [InlineData("ar", "يتولى GitHub")]
    public void A_Work_review_type_that_starts_with_a_pull_request_shows_only_the_settings_that_apply(string code, string line)
    {
        UseLanguage(code);
        IRenderedComponent<ReviewTypesSection> section = Types([LINK, FIGMA_KIND, PULL]);
        const string fields = "#new-review-type-fields";
        section.Find($"{fields}-name").Change("Code review");
        section.Find($"{fields}-rule").Change(((int)ApprovalRule.AnyOne).ToString());

        PickKind(section, 3);

        Assert.StartsWith(line, section.Find($"{fields}-github").TextContent);
        Assert.Empty(section.FindAll($"{fields}-approve, {fields}-changes, {fields}-hide-reject, {fields}-reject, {fields}-reviewer, {fields}-rule, {fields}-approvals"));
        Assert.NotNull(section.Find($"{fields}-days"));
        Assert.Equal("1", section.Find($"{fields}-github-approvals").GetAttribute("value"));
        AssertFitsAPhone(section);

        PickKind(section, 2);
        Assert.NotNull(section.Find($"{fields}-approve"));
        Assert.Empty(section.FindAll($"{fields}-approvals"));

        PickKind(section, 3);
        section.Find($"{fields}-github-approvals").Change("2");
        section.Find("#new-review-type-form").Submit();
        ReviewTypeForm sent = Assert.Single(_savedTypes);
        Assert.Equal((PULL.Id, ApprovalRule.AtLeast, 2), (sent.DeliverableKindId, sent.Rule, sent.ApprovalsAsked));
    }

    [Theory]
    [InlineData("en", "GitHub decides", "Approvals needed when GitHub requires none")]
    [InlineData("ar", "القرار في GitHub", "الموافقات المطلوبة حين لا يشترط GitHub شيئًا")]
    public void A_type_that_starts_with_a_pull_request_is_summed_up_without_verdicts(string code, string decides, string approvals)
    {
        UseLanguage(code);
        ReviewTypeView type = ReviewTypeView.From(new ReviewTypeForm { TeamId = TEAM, Name = "Code review", DeliverableKindId = PULL.Id, Rule = ApprovalRule.AtLeast, ApprovalsAsked = 2 }, 7);

        string shown = Types([LINK, PULL], type).Find("#review-type-7").TextContent;

        Assert.All([decides, approvals, "(2)"], words => Assert.Contains(words, shown));
        Assert.DoesNotContain(" / ", shown);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_pull_request_the_team_does_not_offer_is_listed_only_on_a_type_that_has_it(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ReviewTypesSection> section = Types([LINK, PULL with { IsOffered = false }], Check(PULL.Id));

        Assert.Equal(2, section.FindAll("#new-review-type-fields-deliverable-kind option").Count);
        Assert.Equal(3, section.FindAll("#review-type-7-fields-deliverable-kind option").Count);
        Assert.NotNull(section.Find("#review-type-7-fields-github"));
    }

    [Fact]
    public void A_type_whose_pull_request_kind_gives_way_to_another_teams_still_starts_with_a_pull_request()
    {
        UseLanguage("en");
        IRenderedComponent<ReviewTypesSection> section = Types([LINK, PULL]);
        section.Find("#new-review-type-fields-name").Change("Code review");
        PickKind(section, 2);

        section.Render(parameters => parameters.Add(component => component.Kinds, new[] { LINK, PULL with { Id = 24 } }));
        section.Find("#new-review-type-form").Submit();

        Assert.Equal(24, Assert.Single(_savedTypes).DeliverableKindId);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_type_that_starts_with_a_pull_request_asks_for_its_address_with_the_types_defaults(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RequestApproval> ask = await AskCodeReviewAsync(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true });

        Assert.Empty(ask.FindAll("#review-reviewers-0, [id^=review-reviewers-0-remove]"));
        Assert.Equal("2", ask.Find("#review-github-approvals-0").GetAttribute("value"));
        ask.Find("#request-approval-form").Submit();
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)));
        AssertFitsAPhone(ask);

        ask.Find("#review-pull-request-0").Change(PULL_URL);
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = SentPart();
        Assert.Equal((8L, PULL.Id, PULL_URL, 2, new DateOnly(2026, 12, 18), 0, null),
            (sent.TypeId, sent.KindId, sent.PullRequestUrl, sent.ApprovalsAsked, sent.DueDate, sent.ReviewerIds.Count, sent.TeamId));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Another_kind_picked_for_such_a_type_asks_as_the_type_says_and_the_pull_request_its_approvals(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RequestApproval> ask = await AskCodeReviewAsync(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true });

        Pick(ask, ("#review-kind-0", 1));
        Assert.Empty(ask.FindAll("#review-pull-request-0, #review-github-approvals-0"));
        Pick(ask, ("#review-kind-0", 2));
        Assert.Equal("2", ask.Find("#review-github-approvals-0").GetAttribute("value"));
        Pick(ask, ("#review-kind-0", 1));
        ask.Find("#review-link-0").Change(FIGMA);
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = SentPart();
        Assert.Equal((LINK.Id, string.Empty, ApprovalRule.AtLeast, 2), (sent.KindId, sent.PullRequestUrl, sent.Rule, sent.ApprovalsAsked));
        Assert.Equal([DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.OMAR.Id], sent.ReviewerIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_pull_request_picked_and_left_again_keeps_whom_the_request_asked(string code)
    {
        UseLanguage(code);
        TeamSummary team = new(TEAM, "Studio", null, TeamRights.NONE);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD, DefaultServerAnswers.OMAR], [], [team], [], [LINK, PULL]));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));
        await ask.WaitForElement("#request-approval-open").ClickAsync();
        ask.WaitForElement("#review-kind-0");
        ask.Pick("review-reviewers-0", 0);
        ask.Pick("review-reviewers-0-add", 0);
        ask.Pick("review-reviewers-0-add", 0);
        ask.Find("#review-rule-0").Change(((int)ApprovalRule.AtLeast).ToString());
        ask.Find("#review-approvals-0").Change("3");

        Pick(ask, ("#review-kind-0", 2));
        Assert.Empty(ask.FindAll("#review-rule-0, #review-approvals-0"));
        ask.Find("#review-github-approvals-0").Change("1");
        Pick(ask, ("#review-kind-0", 0));
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = SentPart();
        Assert.Equal((null, TEAM, ApprovalRule.AtLeast, 3), (sent.KindId, sent.TeamId, sent.Rule, sent.ApprovalsAsked));
        Assert.Equal([DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.OMAR.Id], sent.ReviewerIds);
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("en", true)]
    [InlineData("ar", true)]
    public async Task Asking_such_a_type_again_keeps_its_pull_request_and_offers_reviewers_only_when_GitHub_cannot_be_read(string code, bool isUnreadable)
    {
        UseLanguage(code);
        TaskDetail detail = Asked(PULL, string.Empty);
        DeliverableView sentBack = detail.Review!.Deliverables[0] with
        {
            TypeId = 8,
            IsPending = false,
            Outcome = ReviewOutcome.ChangesRequested,
            Rule = ApprovalRule.AtLeast,
            ApprovalsAsked = 2,
            PullRequest = new PullRequestView(PULL_URL, "alnoor/site", 7, "Draw the new hero", PullRequestState.Open, false, "omar-dev", DateTimeOffset.UnixEpoch, null, "hero", "main",
                new PullRequestSize(1, 2, 3), isUnreadable, false, true, [], ReviewDecision.ChangesRequested, [], DateTimeOffset.UnixEpoch),
        };
        IRenderedComponent<RequestApproval> ask = await AskCodeReviewAsync(detail with { Review = detail.Review with { Deliverables = [sentBack] } });

        Assert.Empty(ask.FindAll("#review-pull-request-0"));
        Assert.Equal("2", ask.Find(isUnreadable ? "#review-approvals-0" : "#review-github-approvals-0").GetAttribute("value"));
        Assert.Equal(isUnreadable, ask.FindAll("[id^=review-reviewers-0]:not([id$=refusal])").Count > 0);
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = SentPart();
        Assert.Equal((8L, PULL_URL, 0, 2), (sent.TypeId, sent.PullRequestUrl, sent.ReviewerIds.Count, sent.ApprovalsAsked));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_task_shows_the_kind_with_its_icon_and_opens_the_link_in_a_new_tab(string code)
    {
        UseLanguage(code);

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(FIGMA_KIND, FIGMA)));
        review.WaitForAssertion(() => Assert.NotNull(review.Find("#deliverable-kind-5")));

        IElement link = review.Find("#deliverable-kind-5-link");
        Assert.Equal((FIGMA, "_blank", "noopener noreferrer"), (link.GetAttribute("href"), link.GetAttribute("target"), link.GetAttribute("rel")));
        Assert.Equal("Figma file", link.TextContent.Trim());
        Assert.NotNull(review.Find("#deliverable-kind-5 svg"));
        AssertFitsAPhone(review);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_kind_that_carries_a_file_shows_no_link(string code)
    {
        UseLanguage(code);

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(DECK, string.Empty)));
        review.WaitForAssertion(() => Assert.NotNull(review.Find("#deliverable-kind-5")));

        Assert.Equal("Brand deck", review.Find("#deliverable-kind-5").TextContent.Trim());
        Assert.Empty(review.FindAll("#deliverable-kind-5-link"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Asking_again_offers_the_link_to_change_for_a_kind_that_carries_one(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService>(service => service.ResubmitAsync(default!, default));
        TaskDetail detail = Asked(FIGMA_KIND, FIGMA);
        detail = detail with { Review = detail.Review! with { Deliverables = [detail.Review.Deliverables[0] with { CanResubmit = true }] } };
        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(detail));
        await review.WaitForElement("#resubmit-review-dialog-5-open").ClickAsync();

        Assert.Equal(FIGMA, review.Find("#resubmit-link-5").GetAttribute("value"));
        review.Find("#resubmit-link-5").Change("https://www.figma.com/file/second");
        review.Find("#resubmit-review-dialog-5-form").Submit();

        ResubmitForm sent = Assert.Single(Server.CallsTo<IReviewService>(service => service.ResubmitAsync(default!, default))).Argument<ResubmitForm>();
        Assert.Equal((5L, "https://www.figma.com/file/second"), (sent.DeliverableId, sent.Link));
    }

    /// <summary>The team's Review types <paramref name="types" />, as a lead sees them, who saves into <see cref="_savedTypes" />.</summary>
    private IRenderedComponent<ReviewTypesSection> Types(DeliverableKindView[] kinds, params ReviewTypeView[] types) => Render<ReviewTypesSection>(parameters => parameters
        .Add(component => component.TeamId, TEAM)
        .Add(component => component.CanEdit, true)
        .Add(component => component.Types, types)
        .Add(component => component.Kinds, kinds)
        .Add(component => component.Save, form =>
        {
            _savedTypes.Add(form);
            return Task.CompletedTask;
        }));

    /// <summary>Picks the option at <paramref name="place" /> of the kinds a new type may start with, none being the first.</summary>
    private static void PickKind(IRenderedComponent<ReviewTypesSection> section, int place) => Pick(section, ("#new-review-type-fields-deliverable-kind", place));

    private static void Pick<TComponent>(IRenderedComponent<TComponent> shown, (string Select, int Place) option) where TComponent : IComponent =>
        shown.Find(option.Select).Change(shown.FindAll($"{option.Select} option")[option.Place].GetAttribute("value"));

    /// <summary>The request form of <paramref name="task" /> opened on a Code review type that starts with a pull request.</summary>
    private async Task<IRenderedComponent<RequestApproval>> AskCodeReviewAsync(TaskDetail task)
    {
        OfferedReviewType type = new(8, ReviewKind.WorkReview, "Code review", null, DefaultServerAnswers.SAAD.Id, null, new DateOnly(2026, 12, 18), ApprovalRule.AtLeast, 2, false, false, PULL.Id);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [DefaultServerAnswers.OMAR], [], [type], [LINK, PULL]));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(task));
        await ask.WaitForElement("#ask-type-8").ClickAsync();
        return ask;
    }

    private DeliverableForm SentPart() =>
        Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default))).Argument<RequestApprovalForm>().Deliverables);

    private IRenderedComponent<RequestApproval> Ask(params DeliverableKindView[] kinds)
    {
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [], kinds));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));
        ask.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<IReviewService>(service => service.GetRequestOptionsAsync(0, default))));
        ask.Find("#request-approval-open").Click();
        return WaitUntilEditable(ask);
    }

    private static string Plain(string text) => text switch
    {
        "عمل آخر" => "Other work",
        "رابط" => "Link",
        _ => text,
    };

    private static TaskDetail Asked(DeliverableKindView kind, string link) => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Pending, false,
        [
            new DeliverableView(5, "", false, ApprovalRule.AnyOne, ReviewOutcome.Pending, false, 0, 1, [], [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, [])], IsPending: true,
                Kind: new DeliverableKindSummary(kind.Id, kind.Name, kind.Carries, kind.Icon), Link: link),
        ], true),
    };

    /// <summary>The team's Review type that preselects the kind with <paramref name="kindId" />.</summary>
    private static ReviewTypeView Check(long kindId) => ReviewTypeView.From(new ReviewTypeForm { TeamId = TEAM, Name = "Art check", DeliverableKindId = kindId }, 7);

    private static DeliverableKindView Kind(long id, string name) => new(id, TEAM, "Art", name, DeliverableCarries.Link, string.Empty, DeliverableIcon.Link, true, false);
}
