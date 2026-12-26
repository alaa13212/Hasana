using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>What starts a Rule, as the Rules page tells it and as it is chosen.</summary>
public sealed class RuleTriggerScreenTests : LocalisedContextBase
{
    private const long DOING = 31;
    private const long MONA = 41;
    private const long ART = 51;
    private const long SIZE = 61;
    private const long LARGE = 612;
    private const long NOTES = 62;
    private const long URGENT = 71;
    private const long BANNER = 81;
    private const long UNSEEN = 99;

    private static readonly RuleChoices CHOICES = new(
        [new RuleSection(DOING, "Doing")],
        [new PersonSummary(MONA, "Mona Al-Saud", string.Empty), new PersonSummary(42, "سامي ناصر", string.Empty)],
        [new FilterChoice(ART, "Art")],
        [
            new CustomFieldSummary(SIZE, "Size", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(611, "Small"), new CustomFieldOptionSummary(LARGE, "Large")]),
            new CustomFieldSummary(NOTES, "Notes", CustomFieldKind.Text, []),
        ],
        [new TagSummary(URGENT, "عاجل", default)])
    {
        Forms = [new FilterChoice(BANNER, "Banner request")],
    };

    private readonly StubBrowserElements _elements = new();

    public RuleTriggerScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Answer();
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(83, 1));
    }

    public static TheoryData<string, string, RuleTrigger> Sentences()
    {
        TheoryData<string, string, RuleTrigger> sentences = new();
        foreach ((RuleTrigger trigger, string english, string arabic) in Told())
        {
            sentences.Add("en", english, trigger);
            sentences.Add("ar", arabic, trigger);
        }

        return sentences;
    }

    [Theory]
    [MemberData(nameof(Sentences))]
    public void The_list_tells_what_starts_a_rule_in_a_whole_sentence(string code, string sentence, RuleTrigger trigger)
    {
        UseLanguage(code);
        Answer(trigger);

        IRenderedComponent<ProjectRulesPage> page = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(sentence, page.Find("#rules .rule-starts > p").TextContent);
    }

    [Theory]
    [InlineData("en", "Choose a person", "A task is assigned to سامي ناصر")]
    [InlineData("ar", "اختر شخصًا", "تُسند مهمة إلى سامي ناصر")]
    public void A_person_a_team_and_a_tag_are_picked_from_a_list(string code, string choose, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenTrigger();

        page.Find("#rule-choice-RuleTriggerKindAssignedToPersonChosen").Click();
        Assert.Contains(choose, page.Find("#rule-trigger-person").TextContent);
        Pick(page, ("person", "سامي ناصر"));
        Assert.Contains(sentence, page.Find("#rule-trigger").TextContent);
        Assert.Equal(new RuleTrigger(RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen, null, null) { PersonId = 42 }, Save(page));

        page.Find("#rule-choice-RuleTriggerKindLandedInIntakeChosen").Click();
        Pick(page, ("team", "Art"));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen, null, null) { TeamId = ART }, Save(page));

        page.Find("#rule-choice-RuleTriggerKindTagRemovedChosen").Click();
        Pick(page, ("tag", "عاجل"));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen, null, null) { TagId = URGENT }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose a form", "A task is made by the form “Banner request”, or it is filled in on one")]
    [InlineData("ar", "اختر نموذجًا", "تُنشأ مهمة بواسطة النموذج «Banner request» أو يُعبَّأ على مهمة")]
    public void A_form_is_picked_from_those_of_the_project_or_any_starts_the_rule(string code, string choose, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenTrigger();

        page.Find("#rule-choice-RuleTriggerKindFormFilledInAny").Click();
        Assert.Equal(Of(RuleTriggerKind.FormFilledIn), Save(page));

        page.Find("#rule-choice-RuleTriggerKindFormFilledInChosen").Click();
        Assert.Contains(choose, page.Find("#rule-trigger-form").TextContent);
        Pick(page, ("form", "Banner request"));
        Assert.Contains(sentence, page.Find("#rule-trigger").TextContent);
        Assert.Equal(Chosen(RuleTriggerKind.FormFilledIn) with { FormId = BANNER }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "It is set to \u2068Large\u2069")]
    [InlineData("ar", "يُحدَّد بالقيمة \u2068Large\u2069")]
    public void A_field_is_picked_with_what_happens_to_it_or_the_option_it_gets(string code, string option)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenTrigger();
        page.Find("#rule-choice-RuleTriggerKindFieldChangedAny").Click();
        Assert.Empty(page.FindAll("#rule-trigger-value"));

        Pick(page, ("field", "Size"));
        IReadOnlyList<string> offered = page.FindAll("#rule-trigger-value option").Select(item => item.TextContent).ToList();
        Assert.Equal((6, option), (offered.Count, offered[^1]));
        page.Find("#rule-trigger-value").Change("5");
        Assert.Equal("true", page.Find("#rule-choice-RuleTriggerKindFieldChangedAny").GetAttribute("aria-pressed"));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.FieldChanged, RuleTriggerChoice.Chosen, null, null) { FieldId = SIZE, OptionId = LARGE }, Save(page));

        Pick(page, ("field", "Notes"));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.FieldChanged, RuleTriggerChoice.Any, null, null) { FieldId = NOTES }, Save(page));
        page.Find("#rule-trigger-value").Change("3");
        Assert.Equal(new RuleTrigger(RuleTriggerKind.FieldChanged, RuleTriggerChoice.Cleared, null, null) { FieldId = NOTES }, Save(page));
    }

    [Theory]
    [InlineData("en", "It is 2 working days before a task's start date")]
    [InlineData("ar", "قبل يومي عمل من تاريخ البدء لمهمة")]
    public void A_day_is_counted_from_a_date(string code, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenTrigger();
        _elements.ScrolledInto.Clear();
        page.Find("#rule-choice-RuleTriggerKindAddedToProjectAny").Click();
        Assert.Empty(_elements.ScrolledInto);
        page.Find("#rule-choice-RuleTriggerKindDateComingAny").Click();
        Assert.Equal(["rule-choice-details"], _elements.ScrolledInto);
        Assert.Empty(page.FindAll("#rule-trigger-count"));
        Assert.Equal(Coming(RuleDate.Due, RuleDay.ON_THE_DATE), Save(page));

        page.Find("#rule-trigger-date").Change("1");
        page.Find("#rule-trigger-side").Change("0");
        page.Find("#rule-trigger-count").Change("2");
        page.Find("#rule-trigger-unit").Change("1");
        Assert.Contains(sentence, page.Find("#rule-trigger").TextContent);
        Assert.Equal(Coming(RuleDate.Start, new RuleDay(-2, RuleDayUnit.WorkingDays)), Save(page));

        page.Find("#rule-trigger-side").Change("2");
        page.Find("#rule-trigger-count").Change("9999");
        Assert.Equal(Coming(RuleDate.Start, new RuleDay(RuleDay.MAX_COUNT, RuleDayUnit.WorkingDays)), Save(page));
        page.Find("#rule-trigger-side").Change("1");
        Assert.Equal(Coming(RuleDate.Start, RuleDay.ON_THE_DATE), Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A task's requested date is cleared")]
    [InlineData("ar", "يُمسح التاريخ المطلوب لمهمة")]
    public void A_change_of_a_date_is_picked_with_what_happens_to_it(string code, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenTrigger();

        page.Find("#rule-choice-RuleTriggerKindDateChangedAny").Click();
        page.Find("#rule-trigger-date").Change("2");
        page.Find("#rule-trigger-change").Change("3");

        Assert.Contains(sentence, page.Find("#rule-trigger").TextContent);
        Assert.Equal(new RuleTrigger(RuleTriggerKind.DateChanged, RuleTriggerChoice.Cleared, null, null) { Date = RuleDate.Requested }, Save(page));
    }

    [Theory]
    [InlineData("en", "This project lists no custom fields.", "This project lists no tags yet.")]
    [InlineData("ar", "لا حقول مخصصة في قائمة هذا المشروع.", "لا وسوم في هذا المشروع بعد.")]
    public void A_project_without_fields_or_tags_says_so(string code, string noFields, string noTags)
    {
        UseLanguage(code);
        Answer(RuleChoices.NONE);
        IRenderedComponent<RulePage> page = OpenTrigger();

        page.Find("#rule-choice-RuleTriggerKindFieldChangedAny").Click();
        Assert.Equal(noFields, page.Find("#rule-trigger-field-none").TextContent);
        page.Find("#rule-choice-RuleTriggerKindTagAddedChosen").Click();
        page.Find("#rule-trigger-tag").Click();
        Assert.Equal(noTags, page.Find("#rule-trigger-tag-empty").TextContent);
    }

    [Theory]
    [InlineData("en", "A tag off the project's list")]
    [InlineData("ar", "وسم ليس في قائمة المشروع")]
    public void The_pane_says_that_the_tag_of_a_saved_rule_is_off_the_list(string code, string picked)
    {
        UseLanguage(code);
        Answer(Chosen(RuleTriggerKind.TagAdded) with { TagId = UNSEEN });
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));

        page.Find("#rule-trigger").Click();

        Assert.Equal(picked, page.Find("#rule-trigger-tag").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_kind_of_trigger_is_offered_asks_for_what_it_names_and_is_told_with_it(string code)
    {
        UseLanguage(code);
        List<RuleTrigger> complete = [.. Enum.GetValues<RuleTriggerKind>().SelectMany(CompleteTriggers).Where(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH).CanStartOn)];
        Assert.Equal(Enum.GetValues<RuleTriggerKind>().Except([RuleTriggerKind.TriageTargetPassed, RuleTriggerKind.NewlyMine, RuleTriggerKind.BackToMe]), complete.Select(trigger => trigger.Kind).Distinct());
        IRenderedComponent<RulePage> page = OpenTrigger();
        foreach (IGrouping<string, RuleTrigger> offered in complete.GroupBy(OfferOf))
        {
            page.Find($"#rule-choice-{offered.Key}").Click();
            Assert.True(offered.Any(IsNamingNothing) || page.FindAll("#rule-choice-details").Count == 1, $"{offered.Key} asks for nothing");
        }

        Answer([.. complete]);
        string[] told = [.. Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH)).FindAll("#rules .rule-starts > p").Select(cell => cell.TextContent)];
        Assert.Equal(complete.Count, told.Length);
        IStringLocalizer<Strings> words = Services.GetRequiredService<IStringLocalizer<Strings>>();
        foreach ((RuleTrigger trigger, string sentence) in complete.Zip(told))
        {
            LocalizedString offer = words[OfferOf(trigger)];
            Assert.False(offer.ResourceNotFound, offer.Name);
            Assert.True(IsNamingNothing(trigger) == (sentence == offer.Value), $"{trigger} is told as {sentence}");
        }
    }

    private static string OfferOf(RuleTrigger trigger) => RuleText.KeyOf(trigger with { Choice = trigger.Kind.HasOneEntry() ? RuleTriggerChoice.Any : trigger.Choice }, isOfIntake: false);

    private static bool IsNamingNothing(RuleTrigger trigger) => trigger == new RuleTrigger(trigger.Kind, trigger.Choice, null, null);

    /// <summary>Every complete trigger of a kind, each part it names given one value.</summary>
    private static IEnumerable<RuleTrigger> CompleteTriggers(RuleTriggerKind kind) =>
        from choice in Enum.GetValues<RuleTriggerChoice>()
        from parts in Enumerable.Range(0, 1 << 10)
        let trigger = new RuleTrigger(kind, choice, Has(parts, 0) ? DOING : null, Has(parts, 1) ? WorkStatus.Done : null)
        {
            PersonId = Has(parts, 2) ? MONA : null,
            TeamId = Has(parts, 3) ? ART : null,
            FieldId = Has(parts, 4) ? SIZE : null,
            OptionId = Has(parts, 5) ? LARGE : null,
            TagId = Has(parts, 6) ? URGENT : null,
            Date = Has(parts, 7) ? RuleDate.Due : null,
            Day = Has(parts, 8) ? RuleDay.ON_THE_DATE : null,
            FormId = Has(parts, 9) ? BANNER : null,
        }
        where trigger.IsComplete
        select trigger;

    private static bool Has(int parts, int place) => (parts & 1 << place) != 0;

    private static IEnumerable<(RuleTrigger Trigger, string English, string Arabic)> Told()
    {
        yield return (Of(RuleTriggerKind.AssignedToPerson), "A task is assigned to anyone", "تُسند مهمة إلى أي شخص");
        yield return (Chosen(RuleTriggerKind.AssignedToPerson) with { PersonId = MONA }, "A task is assigned to Mona Al-Saud", "تُسند مهمة إلى Mona Al-Saud");
        yield return (Chosen(RuleTriggerKind.AssignedToPerson) with { PersonId = UNSEEN }, "A task is assigned to something that was removed", "تُسند مهمة إلى شيء أُزيل");
        yield return (Chosen(RuleTriggerKind.AssignedToTeam) with { TeamId = ART }, "A task is assigned to the team “Art”", "تُسند مهمة إلى الفريق «Art»");
        yield return (Chosen(RuleTriggerKind.AssignedToTeam) with { TeamId = UNSEEN }, "A task is assigned to something private", "تُسند مهمة إلى شيء خاص");
        yield return (Chosen(RuleTriggerKind.LandedInIntake) with { TeamId = ART }, "A task lands in the Intake of the team “Art”", "تصل مهمة إلى طلبات الفريق «Art»");
        yield return (Chosen(RuleTriggerKind.TagAdded) with { TagId = URGENT }, "A task gets the tag “عاجل”", "يُضاف إلى مهمة الوسم «عاجل»");
        yield return (Chosen(RuleTriggerKind.TagRemoved) with { TagId = UNSEEN }, "A task loses a tag that is off the project's list", "يُزال من مهمة وسم ليس في قائمة المشروع");
        yield return (Of(RuleTriggerKind.FieldChanged) with { FieldId = SIZE }, "A task has the field “Size” set, changed or cleared", "في مهمة، يُحدَّد الحقل «Size» أو يتغير أو يُمسح");
        yield return (Chosen(RuleTriggerKind.FieldChanged) with { FieldId = SIZE, OptionId = LARGE }, "A task has the field “Size” set to “Large”", "في مهمة، يُحدَّد الحقل «Size» بالقيمة «Large»");
        yield return (Of(RuleTriggerKind.FieldChanged) with { FieldId = UNSEEN }, "A task has something private set, changed or cleared", "في مهمة، يُحدَّد شيء خاص أو يتغير أو يُمسح");
        yield return (Of(RuleTriggerKind.FormFilledIn), "A task is made by any form, or one is filled in on it", "تُنشأ مهمة بأي نموذج أو يُعبَّأ عليها");
        yield return (Chosen(RuleTriggerKind.FormFilledIn) with { FormId = BANNER }, "A task is made by the form “Banner request”, or it is filled in on one", "تُنشأ مهمة بواسطة النموذج «Banner request» أو يُعبَّأ على مهمة");
        yield return (Chosen(RuleTriggerKind.FormFilledIn) with { FormId = UNSEEN }, "A task is made by something private, or it is filled in on one", "تُنشأ مهمة بواسطة شيء خاص أو يُعبَّأ على مهمة");
        yield return (new RuleTrigger(RuleTriggerKind.DateChanged, RuleTriggerChoice.Set, null, null) { Date = RuleDate.Due }, "A task's due date is set", "يُحدَّد تاريخ الاستحقاق لمهمة");
        yield return (Coming(RuleDate.Due, RuleDay.ON_THE_DATE), "A task's due date comes", "يحل تاريخ الاستحقاق لمهمة");
        yield return (Coming(RuleDate.Due, new RuleDay(-1, RuleDayUnit.Days)), "It is 1 day before a task's due date", "قبل يوم واحد من تاريخ الاستحقاق لمهمة");
        yield return (Coming(RuleDate.Requested, new RuleDay(3, RuleDayUnit.Days)), "It is 3 days after a task's requested date", "بعد 3 أيام من التاريخ المطلوب لمهمة");
    }

    private static RuleTrigger Of(RuleTriggerKind kind) => new(kind, RuleTriggerChoice.Any, null, null);

    private static RuleTrigger Chosen(RuleTriggerKind kind) => new(kind, RuleTriggerChoice.Chosen, null, null);

    private static RuleTrigger Coming(RuleDate date, RuleDay day) => Of(RuleTriggerKind.DateComing) with { Date = date, Day = day };

    private static ProjectRules Rules(RuleChoices choices, params RuleTrigger[] triggers) => new(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", CanChange: true, IsPaused: false, choices,
        triggers.Select((trigger, index) => new RuleView(index + 1, "Watch", IsOn: true, trigger, [new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done)])).ToList());

    /// <summary>Picks the item with a name in the picker of one part of the trigger.</summary>
    private static void Pick(IRenderedComponent<RulePage> page, (string Part, string Name) item)
    {
        page.Find($"#rule-trigger-{item.Part}").Click();
        page.FindAll($"#rule-trigger-{item.Part}-options .picker-option").Single(option => option.TextContent.Trim() == item.Name).Click();
    }

    private void Answer(params RuleTrigger[] triggers) => Answer(CHOICES, triggers);

    private void Answer(RuleChoices choices, params RuleTrigger[] triggers)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), Rules(choices, triggers));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), choices);
    }

    /// <summary>Opens a new Rule, named and with an action, at the choices of what starts it.</summary>
    private IRenderedComponent<RulePage> OpenTrigger()
    {
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH));
        page.Find("#rule-name").Change("Watch");
        page.Find("#rule-action-0").Click();
        page.Find("#rule-choice-RuleActionKindSetStatus").Click();
        page.Find("#rule-action-status").Change("1");
        page.Find("#rule-trigger").Click();
        return page;
    }

    /// <summary>Saves the Rule and answers the trigger that was sent.</summary>
    private RuleTrigger Save(IRenderedComponent<RulePage> page)
    {
        page.Find("#rule-builder").Submit();
        return Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))[^1].Trigger.ToTrigger()!.Value;
    }
}
