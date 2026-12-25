using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>What a Rule does, as the Rules pages tell it, as it is chosen, and what the builder says will come of it.</summary>
public sealed class RuleActionScreenTests : LocalisedContextBase
{
    private const long MONA = 41;
    private const long SAMI = 42;
    private const long OMAR = 43;
    private const long ART = 51;
    private const long UNSEEN = 99;
    private const string HELLO = "Hello [@Mona Al-Saud](hasana:person/41)";

    private static readonly RuleChoices CHOICES = new([], [new PersonSummary(MONA, "Mona Al-Saud", string.Empty), new PersonSummary(SAMI, "سامي ناصر", string.Empty), new PersonSummary(OMAR, "Omar Haddad", string.Empty)],
        [new FilterChoice(ART, "Art")], [], [])
    {
        Assignees = [new RuleAssignee(MONA, "Art", IsDirect: true), new RuleAssignee(SAMI, "Studio", IsDirect: false)],
        Comments = [new RuleCommentExcerpt(HELLO, "Hello @Mona Al-Saud")],
    };

    public RuleActionScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Answer();
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(83, 1));
    }

    public static TheoryData<string, string, RuleEffect> Sentences()
    {
        TheoryData<string, string, RuleEffect> sentences = new();
        foreach ((RuleEffect effect, string english, string arabic) in Told())
        {
            sentences.Add("en", english, effect);
            sentences.Add("ar", arabic, effect);
        }

        return sentences;
    }

    [Theory]
    [MemberData(nameof(Sentences))]
    public void The_list_tells_what_a_rule_does_in_a_whole_sentence(string code, string sentence, RuleEffect effect)
    {
        UseLanguage(code);
        Answer(effect);

        IRenderedComponent<ProjectRulesPage> page = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(sentence, page.Find("#rules .rule-does > p").TextContent);
    }

    [Theory]
    [InlineData("en", "The task goes straight to Mona Al-Saud.", "The task goes to Studio's Intake, with سامي ناصر as Suggested assignee.", "The task goes to Art's Intake.")]
    [InlineData("ar", "تذهب المهمة إلى Mona Al-Saud مباشرة.", "تذهب المهمة إلى طلبات فريق Studio، وسامي ناصر المُسنَد إليه المقترح.", "تذهب المهمة إلى طلبات فريق Art.")]
    public void A_person_or_team_is_picked_and_the_step_says_whose_Intake_the_task_goes_to(string code, string direct, string suggested, string team)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("Assign");
        Assert.Empty(page.FindAll("#rule-action-0-hint"));

        page.Find("#rule-action-person").Click();
        Assert.Equal(["Mona Al-Saud", "سامي ناصر"], page.FindAll("#rule-action-person-options .picker-option").Select(option => option.TextContent.Trim()));
        page.Find("#rule-action-person").Click();
        Pick(page, ("person", "Mona Al-Saud"));
        Assert.Equal(direct, page.Find("#rule-action-0-hint").TextContent);
        Pick(page, ("person", "سامي ناصر"));
        Assert.Equal(suggested, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign) with { PersonId = SAMI }, Save(page));

        page.Find("#rule-assign-team").Click();
        Assert.Empty(page.FindAll("#rule-action-0-hint"));
        Pick(page, ("team", "Art"));
        Assert.Equal(team, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign) with { TeamId = ART }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Add a comment and mention the assignee, whoever set the rule off", "The comment is the rule's own.")]
    [InlineData("ar", "أضف تعليقًا مع الإشارة إلى المُسنَد إليه، من شغّل القاعدة", "يظهر التعليق باسم القاعدة.")]
    public void A_comment_is_written_with_whom_it_mentions(string code, string sentence, string hint)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("AddComment");

        page.Find("#rule-action-comment").Input("Ready");
        page.Find("#rule-action-mentions-Assignee").Change(true);
        page.Find("#rule-action-mentions-SetOffBy").Change(true);

        Assert.Contains(sentence, page.Find("#rule-action-0").TextContent);
        Assert.StartsWith(hint, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddComment) with { Comment = "Ready", Roles = RuleRoles.Assignee | RuleRoles.SetOffBy }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Add followers: Omar Haddad, the Requester")]
    [InlineData("ar", "أضف متابعين: Omar Haddad، طالب المهمة")]
    public void Followers_are_picked_by_name_and_by_what_they_are_to_the_task(string code, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("AddFollowers");
        Assert.Empty(page.FindAll("#rule-action-following-SetOffBy"));

        page.Find("#rule-action-followers").Change("3");
        page.Find("#rule-action-following-Requester").Change(true);

        Assert.Contains(sentence, page.Find("#rule-action-0").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddFollowers) with { People = RulePeople.Of([OMAR]), Roles = RuleRoles.Requester }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_kind_of_action_is_offered_and_asks_for_what_it_names(string code)
    {
        UseLanguage(code);
        IStringLocalizer<Strings> words = Services.GetRequiredService<IStringLocalizer<Strings>>();
        IRenderedComponent<RulePage> page = OpenAction("SetStatus");

        foreach (RuleActionKind kind in Enum.GetValues<RuleActionKind>())
        {
            LocalizedString offer = words[$"RuleActionKind{kind}"];
            Assert.False(offer.ResourceNotFound, offer.Name);
            page.Find($"#rule-choice-{offer.Name}").Click();
            Assert.Single(page.FindAll("#rule-choice-details"));
            Assert.Contains(offer.Value, page.Find("#rule-action-0").TextContent);
        }
    }

    [Theory]
    [InlineData("en", "Omar Haddad is in no team that takes tasks, so this action is skipped.")]
    [InlineData("ar", "لا ينتمي Omar Haddad إلى أي فريق يستقبل المهام، لذلك يُتخطى هذا الإجراء.")]
    public void Someone_who_left_every_team_is_told_of_to_whoever_only_reads_the_rule(string code, string hint)
    {
        UseLanguage(code);
        Answer(canChange: false, RuleEffect.Of(RuleActionKind.Assign) with { PersonId = OMAR });

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));

        Assert.Equal(hint, page.Find("#rule-action-0-hint").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Skipped: The person is in no team the task can go to.", "Skipped: The task had nobody to mention.", "Skipped: There was nobody to add as a follower.")]
    [InlineData("ar", "تم التخطي: لا ينتمي الشخص إلى فريق يمكن أن تذهب إليه المهمة.", "تم التخطي: لم يكن في المهمة من يُشار إليه.", "تم التخطي: لم يكن هناك من يُضاف متابعًا.")]
    public void A_run_names_what_the_rule_no_longer_does_and_says_why_an_action_was_skipped(string code, params string[] skipped)
    {
        UseLanguage(code);
        Answer(RuleEffect.Of(RuleActionKind.SetStatus) with { Status = WorkStatus.Done });
        RuleRunView run = new(3, new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), RuleRunTask.PRIVATE, RuleTriggerKind.StatusSet, null,
        [
            new RuleRunActionView(1, true, RuleEffect.Of(RuleActionKind.Assign) with { PersonId = UNSEEN }, Refusal.AssigneeNotInTeam),
            new RuleRunActionView(2, true, RuleEffect.Of(RuleActionKind.AddComment) with { Comment = "Hi", Roles = RuleRoles.Assignee }, Refusal.RuleNobodyToMention),
            new RuleRunActionView(3, true, RuleEffect.Of(RuleActionKind.AddFollowers) with { Roles = RuleRoles.Requester }, Refusal.RuleNobodyToFollow),
        ]);
        RuleChoices names = RuleChoices.NONE with { People = [new PersonSummary(UNSEEN, "Huda Karim", string.Empty)], Comments = [new RuleCommentExcerpt("Hi", "Hi there")] };
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [run]) { Names = names });

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));
        page.Find("#rule-runs-tab").Click();

        Assert.Equal(skipped, page.FindAll(".run-skipped").Select(reason => reason.TextContent));
        string told = page.Find(".run-did").TextContent;
        Assert.Contains("Huda Karim", told);
        Assert.Contains("Hi there", told);
    }

    [Theory]
    [InlineData("en", "A rule")]
    [InlineData("ar", "إحدى القواعد")]
    public void A_comment_of_a_rule_the_reader_may_not_know_is_by_a_rule(string code, string name)
    {
        UseLanguage(code);
        CommentView comment = new(1, new ActorSummary(null, string.Empty, ActorKind.Rule) { IsNamed = false }, "<p>Hello</p>", DateTimeOffset.UnixEpoch, IsDeleted: false, IsOwn: true)
        {
            Likes = Application.Likes.LikesView.NONE,
        };

        IRenderedComponent<CommentEntry> entry = Render<CommentEntry>(parameters => parameters.Add(component => component.Comment, comment));

        Assert.Equal(name, entry.Find(".font-medium").TextContent.Trim());
        Assert.Contains(name, entry.Find("[id^=like-]").OuterHtml);
        Assert.Single(entry.FindAll("#delete-comment-1"));
    }

    private static IEnumerable<(RuleEffect Effect, string English, string Arabic)> Told()
    {
        RuleEffect assign = RuleEffect.Of(RuleActionKind.Assign);
        RuleEffect comment = RuleEffect.Of(RuleActionKind.AddComment);
        RuleEffect follow = RuleEffect.Of(RuleActionKind.AddFollowers);
        yield return (assign with { PersonId = MONA }, "Assign the task to Mona Al-Saud", "أسنِد المهمة إلى Mona Al-Saud");
        yield return (assign with { TeamId = ART }, "Assign the task to the team “Art”", "أسنِد المهمة إلى الفريق «Art»");
        yield return (assign, "Assign the task to a person or team that was removed", "أسنِد المهمة إلى شخص أو فريق أُزيل");
        yield return (comment with { Comment = HELLO }, "Add the comment “Hello @Mona Al-Saud”", "أضف التعليق «Hello @Mona Al-Saud»");
        yield return (comment with { Comment = HELLO, Roles = RuleRoles.Requester }, "Add the comment “Hello @Mona Al-Saud” and mention the Requester", "أضف التعليق «Hello @Mona Al-Saud» مع الإشارة إلى طالب المهمة");
        yield return (follow with { People = RulePeople.Of([MONA, SAMI]), Roles = RuleRoles.Assignee }, "Add followers: Mona Al-Saud, سامي ناصر, the assignee", "أضف متابعين: Mona Al-Saud، سامي ناصر، المُسنَد إليه");
        yield return (follow with { People = RulePeople.Of([UNSEEN]) }, "Add followers: something that was removed", "أضف متابعين: شيء أُزيل");
    }

    /// <summary>Picks the item with a name in the picker of one part of the action.</summary>
    private static void Pick(IRenderedComponent<RulePage> page, (string Part, string Name) item)
    {
        page.Find($"#rule-action-{item.Part}").Click();
        page.FindAll($"#rule-action-{item.Part}-options .picker-option").Single(option => option.TextContent.Trim() == item.Name).Click();
    }

    private void Answer(params RuleEffect[] effects) => Answer(canChange: true, effects);

    private void Answer(bool canChange, params RuleEffect[] effects)
    {
        RuleView[] rules = effects.Length == 0 ? [] : [new RuleView(1, "Act", IsOn: true, new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null), effects)];
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(DefaultServerAnswers.LAUNCH, "Launch", canChange, IsPaused: false, CHOICES, rules));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), CHOICES);
    }

    /// <summary>Opens a new Rule, named and started by an added task, at the choices of an action of <paramref name="kind" />.</summary>
    private IRenderedComponent<RulePage> OpenAction(string kind)
    {
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH));
        page.Find("#rule-name").Change("Act");
        page.Find("#rule-trigger").Click();
        page.Find("#rule-choice-RuleTriggerKindAddedToProjectAny").Click();
        page.Find("#rule-action-0").Click();
        page.Find($"#rule-choice-RuleActionKind{kind}").Click();
        return page;
    }

    /// <summary>Saves the Rule and answers what the action that was sent does.</summary>
    private RuleEffect Save(IRenderedComponent<RulePage> page)
    {
        page.Find("#rule-builder").Submit();
        return Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))[^1].Actions[0].ToEffect()!.Value;
    }
}
