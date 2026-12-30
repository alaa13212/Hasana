using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ReviewRulesSectionTests : LocalisedContextBase
{
    private static readonly PersonSummary SARA = DefaultServerAnswers.SARA;

    public ReviewRulesSectionTests() => Services.AddSingleton<IBrowserElements>(new StubBrowserElements());

    [Theory]
    [InlineData("en", "Review rules", "Edit review rules", "Approval completes the task", "Approvals are asked again after the work is submitted again", "No required reviewers", "An approved pull request need not be merged")]
    [InlineData("ar", "قواعد المراجعة", "تعديل قواعد المراجعة", "الموافقة تُكمل المهمة", "تُطلب الموافقات من جديد بعد إعادة تقديم العمل", "لا يوجد مراجعون إلزاميون", "لا يلزم تنفيذ طلب الدمج الموافق عليه")]
    public void A_projects_review_rules_show_in_the_interface_language_and_fit_a_phone(
        string code, string heading, string edit, string completes, string stale, string none, string merge)
    {
        UseLanguage(code);

        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.Equal(heading, section.Find("#review-rules-section h2").TextContent);
        Assert.Equal(edit, section.Find("#edit-review-rules-open").TextContent.Trim());
        Assert.Equal([completes, stale, none, merge], section.FindAll("#review-rules li").Select(rule => rule.TextContent.Trim()));
        AssertFitsAPhone(section);
    }

    [Fact]
    public void The_rules_are_edited_from_how_they_stand()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default),
            new ProjectReviewRules(true, true, [SARA], true));
        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.Contains(SARA.Name, section.Find("#review-rules").TextContent);
        section.Find("#approval-completes").Change(false);
        section.Find("#merge-required").Change(true);
        section.Find($"#required-reviewers-remove-{SARA.Id}").Click();
        section.Find("#edit-review-rules-form").Submit();

        ReviewRulesForm sent = Assert.Single(Server.Sent<IProjectService, ReviewRulesForm>(service => service.SetReviewRulesAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, false, true), (sent.ProjectId, sent.ShouldCompleteOnApproval, sent.ShouldCountStaleApprovals));
        Assert.Empty(sent.RequiredReviewerIds);
        Assert.True(sent.ShouldRequireMerge);
    }

    [Fact]
    public async Task Rules_changed_elsewhere_reach_the_open_form_and_answers_already_changed_stay()
    {
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        UseLanguage("en");
        IRenderedComponent<ReviewRulesSection> section = Show();
        section.Find("#approval-completes").Change(false);
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, true, [SARA], true, true));

        await section.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        section.Find("#edit-review-rules-form").Submit();
        section.Find("#edit-review-rules-form").Submit();

        ReviewRulesForm[] sent = Server.Sent<IProjectService, ReviewRulesForm>(service => service.SetReviewRulesAsync(default!, default)).ToArray();
        Assert.Equal(2, sent.Length);
        Assert.Equal([(false, true, true), (true, true, true)], sent.Select(form => (form.ShouldCompleteOnApproval, form.ShouldCountStaleApprovals, form.ShouldRequireMerge)));
        Assert.All(sent, form => Assert.Equal([SARA.Id], form.RequiredReviewerIds));
    }

    [Theory]
    [InlineData("en", "Can no longer review")]
    [InlineData("ar", "لم يعد بإمكانه المراجعة")]
    public void Only_people_who_may_review_are_offered_and_a_Required_reviewer_who_no_longer_may_stays_with_a_mark(string code, string mark)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetReviewerCandidatesAsync(0, default), [DefaultServerAnswers.OMAR]);
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default),
            new ProjectReviewRules(true, false, [SARA], true) { UnableReviewerIds = [SARA.Id] });
        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.Contains(mark, section.Find("#review-rules").TextContent, StringComparison.Ordinal);
        Assert.Contains(mark, section.Find("#required-reviewers-picked").TextContent, StringComparison.Ordinal);
        section.Find("#required-reviewers").Click();

        Assert.Equal([false, true], section.FindAll("#required-reviewers-options .picker-option").Select(option => option.TextContent.Contains(mark, StringComparison.Ordinal)));
        AssertFitsAPhone(section);
    }

    [Fact]
    public void Someone_who_may_not_change_the_rules_only_reads_them()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default),
            new ProjectReviewRules(true, false, [], false));

        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.NotEmpty(section.FindAll("#review-rules li"));
        Assert.Empty(section.FindAll("#edit-review-rules-open"));
        Assert.Equal("Only the leads of Art, or of a team above it, can change this.", section.Find("#review-rules-note").TextContent);
    }

    [Fact]
    public void Someone_who_may_change_the_rules_is_not_told_who_may()
    {
        UseLanguage("en");

        Assert.Empty(Show().FindAll("#review-rules-note"));
    }

    [Fact]
    public void The_note_for_read_only_rules_speaks_Arabic()
    {
        UseLanguage("ar");
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default),
            new ProjectReviewRules(true, false, [], false));

        Assert.Equal("يستطيع تغيير هذا قادة Art أو قادة أي فريق أعلى منه فقط.", Show().Find("#review-rules-note").TextContent);
    }

    [Fact]
    public void What_the_server_refuses_the_rules_for_shows_in_the_dialog()
    {
        UseLanguage("en");
        IRenderedComponent<ReviewRulesSection> section = Show();
        Server.Refuse<IProjectService>(service => service.SetReviewRulesAsync(default!, default), Refusal.ReviewRulesNotAllowed);

        section.Find("#edit-review-rules-form").Submit();

        Assert.Single(Server.CallsTo<IProjectService>(service => service.SetReviewRulesAsync(default!, default)));
        Assert.NotEmpty(section.Find("#edit-review-rules-form [role=alert]").TextContent);
    }

    private IRenderedComponent<ReviewRulesSection> Show() =>
        Render<ReviewRulesSection>(parameters => parameters.Add(section => section.ProjectId, DefaultServerAnswers.LAUNCH).Add(section => section.TeamName, "Art"));
}
