using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ReviewRulesSectionTests : LocalisedContextBase
{
    private static readonly PersonSummary SARA = StubReviewService.SARA;

    private readonly StubProjectService _projects = new();

    public ReviewRulesSectionTests()
    {
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Review rules", "Edit review rules", "Approval completes the task", "Approvals are asked again after the work is submitted again", "No required reviewers")]
    [InlineData("ar", "قواعد المراجعة", "تعديل قواعد المراجعة", "الموافقة تُكمل المهمة", "تُطلب الموافقات من جديد بعد إعادة تقديم العمل", "لا يوجد مراجعون إلزاميون")]
    public void A_projects_review_rules_show_in_the_interface_language_and_fit_a_phone(
        string code, string heading, string edit, string completes, string stale, string none)
    {
        UseLanguage(code);

        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.Equal(heading, section.Find("#review-rules-section h2").TextContent);
        Assert.Equal(edit, section.Find("#edit-review-rules-open").TextContent.Trim());
        Assert.Equal([completes, stale, none], section.FindAll("#review-rules li").Select(rule => rule.TextContent.Trim()));
        AssertFitsAPhone(section);
    }

    [Fact]
    public void The_rules_are_edited_from_how_they_stand()
    {
        UseLanguage("en");
        _projects.Rules = new ProjectReviewRules(true, true, [SARA], true);
        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.Contains(SARA.Name, section.Find("#review-rules").TextContent);
        section.Find("#approval-completes").Change(false);
        section.Find($"#required-reviewers-remove-{SARA.Id}").Click();
        section.Find("#edit-review-rules-form").Submit();

        ReviewRulesForm sent = Assert.Single(_projects.RuleChanges);
        Assert.Equal((StubProjectService.LAUNCH, false, true), (sent.ProjectId, sent.ShouldCompleteOnApproval, sent.ShouldCountStaleApprovals));
        Assert.Empty(sent.RequiredReviewerIds);
    }

    [Fact]
    public void Someone_who_may_not_change_the_rules_only_reads_them()
    {
        UseLanguage("en");
        _projects.Rules = _projects.Rules with { CanEdit = false };

        IRenderedComponent<ReviewRulesSection> section = Show();

        Assert.NotEmpty(section.FindAll("#review-rules li"));
        Assert.Empty(section.FindAll("#edit-review-rules-open"));
    }

    [Fact]
    public void What_the_server_refuses_the_rules_for_shows_in_the_dialog()
    {
        UseLanguage("en");
        IRenderedComponent<ReviewRulesSection> section = Show();
        _projects.Refusal = Refusal.ReviewRulesNotAllowed;

        section.Find("#edit-review-rules-form").Submit();

        Assert.NotEmpty(section.Find("#edit-review-rules-form [role=alert]").TextContent);
        Assert.Empty(_projects.RuleChanges);
    }

    private IRenderedComponent<ReviewRulesSection> Show() =>
        Render<ReviewRulesSection>(parameters => parameters.Add(section => section.ProjectId, StubProjectService.LAUNCH));
}
