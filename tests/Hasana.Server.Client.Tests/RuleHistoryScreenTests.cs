using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Changes;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The conditions, switches, runs, copies and examples of a project's Rules, and what a Rule someone else saved meanwhile asks.</summary>
public sealed class RuleHistoryScreenTests : LocalisedContextBase
{
    private const long CLOSES = 81;
    private const long FIRST = 31;
    private const long LAST = 32;
    private const long SARA = 41;
    private const string RUNS_ADDRESS = "/projects/1/rules/81?tab=runs";

    private static readonly DateTimeOffset NOW = new(2026, 7, 6, 9, 0, 0, TimeSpan.Zero);

    private static readonly RuleView CLOSING = new(CLOSES, "Close finished work", IsOn: true, new RuleTrigger(RuleTriggerKind.MovedToSection, RuleTriggerChoice.Chosen, LAST, null),
        [new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done), new RuleEffect(RuleActionKind.MoveToSection, FIRST, null)])
    {
        Conditions = new FilterGroup
        {
            Conditions = [Is(FilterField.Status, nameof(WorkStatus.InProgress))],
            Groups = [new FilterGroup { IsAny = true, Conditions = [Is(FilterField.Assignee, $"{SARA}"), Is(FilterField.Tag, "99")] }],
        },
        Version = 4,
        LastSave = new LastSave("Sara Haddad", NOW),
        Recent = new RecentRuns(NOW.AddHours(-3), HasLastSkipped: true, 3),
    };

    private static readonly ProjectRules RULES = new(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", CanChange: true, IsPaused: false,
        RuleChoices.NONE with { Sections = [new RuleSection(FIRST, "Doing"), new RuleSection(LAST, "Finished")] }, [CLOSING, CLOSING with { Id = 82, Conditions = null, Recent = null }])
    {
        ConditionNames = new SearchNames([new SearchName(FilterValueType.Person, SARA, "Sara Haddad"), new SearchName(FilterValueType.Tag, 99, null)]),
    };

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private StubChangeFeed Feed => (StubChangeFeed)Services.GetRequiredService<IChangeFeed>();

    public RuleHistoryScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Answer(RULES);
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(CLOSES, 5));
        Server.Answer<IRuleService, long>(service => service.DuplicateRuleAsync(default!, default), 90);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), RULES.ConditionNames);
    }

    [Theory]
    [InlineData("en", "Status: In progress", "and", "Assignee: Sara Haddad", "or", "Tags: something private", "any of:", "end of the group", "Skipped an action", "No runs in 30 days")]
    [InlineData("ar", "الحالة: قيد التنفيذ", "و", "المكلَّف: Sara Haddad", "أو", "الوسوم: شيء خاص", "أي من:", "نهاية المجموعة", "تخطّت إجراءً", "لا تشغيل منذ 30 يومًا")]
    public void The_list_tells_the_conditions_with_their_groups_and_when_each_rule_last_ran(string code, string status, string and, string person, string or, string tag, string opening, string end, string skipped, string never)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        Assert.Equal([status, $"{and} {opening} {person} {or} {tag} {end}"], page.FindAll("#rules .rule-only-if > .rule-conditions > .rule-condition").Select(WordsOf));
        Assert.Contains(skipped, page.Find("#rules li:first-child .rule-ran").TextContent);
        Assert.NotNull(page.Find("#rules li:first-child .rule-ran time"));
        Assert.Equal(never, page.Find("#rules li:last-child .rule-ran").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Close finished work (copy)", "The copy is below its original and starts switched off.")]
    [InlineData("ar", "Close finished work (نسخة)", "النسخة أسفل الأصل وتبدأ متوقفة.")]
    public void A_copy_is_named_after_its_original_and_said_to_start_off(string code, string name, string copied)
    {
        UseLanguage(code);
        string longName = new('n', DisplayName.MAX_LENGTH);
        Answer(RULES with { Rules = [CLOSING, CLOSING with { Id = 82, Name = longName }] });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        page.Find($"#rule-actions-{CLOSES}-button").Click();
        Assert.Equal("/projects/1/rules/81?tab=runs", page.Find($"#rule-runs-{CLOSES}").GetAttribute("href"));

        page.Find($"#rule-duplicate-{CLOSES}").Click();

        Assert.Equal(copied, page.Find("#rule-copied").TextContent);
        page.Find("#rule-actions-82-button").Click();
        page.Find("#rule-duplicate-82").Click();
        IReadOnlyList<DuplicateRuleForm> sent = Server.Sent<IRuleService, DuplicateRuleForm>(service => service.DuplicateRuleAsync(default!, default));
        Assert.Equal((CLOSES, name), (sent[0].RuleId, sent[0].Name));
        Assert.Equal(DisplayName.MAX_LENGTH, sent[1].Name.Length);
        Assert.EndsWith(name[^3..], sent[1].Name);
    }

    [Fact]
    public void A_copy_of_a_rule_is_listed_before_the_server_answers_and_goes_when_it_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<long> copying = Server.Hold<IRuleService, long>(service => service.DuplicateRuleAsync(default!, default));
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        int count = page.FindAll("#rules > li").Count;
        page.Find($"#rule-actions-{CLOSES}-button").Click();

        page.Find($"#rule-duplicate-{CLOSES}").Click();

        Assert.Equal(count + 1, page.FindAll("#rules > li").Count);
        copying.SetException(new RefusedException(Refusal.UnknownRule));
        page.WaitForAssertion(() => Assert.Equal(count, page.FindAll("#rules > li").Count));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_full_project_offers_no_copy(string code)
    {
        UseLanguage(code);
        Answer(RULES with { Rules = Enumerable.Range(1, Rule.MAX_PER_HOLDER).Select(id => CLOSING with { Id = id }).ToList() });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        page.Find("#rule-actions-1-button").Click();

        Assert.True(page.Find("#rule-duplicate-1").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("en", "Work starts on its Start date", "A task's start date comes → Set the task to In progress")]
    [InlineData("ar", "يبدأ العمل في تاريخ بدئه", "يحل تاريخ البدء لمهمة ← غيّر حالة المهمة إلى «قيد التنفيذ»")]
    public void A_project_without_rules_offers_examples_that_open_filled_in_and_save_nothing(string code, string example, string name)
    {
        UseLanguage(code);
        Answer(RULES with { Rules = [] });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        Assert.Equal(3, page.FindAll("#rule-examples > li").Count);
        IElement link = page.Find("#rule-example-StartDate");
        Assert.Contains(example, link.TextContent);
        AssertFitsAPhone(page);

        Navigation.NavigateTo(link.GetAttribute("href")!);
        IRenderedComponent<RulePage> rule = ShowRule(null);

        Assert.Equal(name, rule.Find("#rule-name").GetAttribute("value"));
        Assert.Empty(Saved());
        Navigation.NavigateTo("/projects/1/rules");
        Assert.EndsWith("/projects/1/rules", Navigation.Uri);
        rule.Find("#rule-builder").Submit();
        RuleForm sent = Assert.Single(Saved());
        Assert.Equal([nameof(WorkStatus.ToDo)], Assert.Single(sent.Conditions!.Conditions).Values);
        Assert.Equal(new RuleTrigger(RuleTriggerKind.DateComing, RuleTriggerChoice.Any, null, null) { Date = RuleDate.Start, Day = RuleDay.ON_THE_DATE }, sent.Trigger.ToTrigger());

        Answer(RULES with { Rules = [], CanChange = false });
        Assert.Empty(ShowRules().FindAll("#rule-examples"));
    }

    [Theory]
    [InlineData("en", "A task is added to the project → Set the task to Done")]
    [InlineData("ar", "تُضاف مهمة إلى المشروع ← غيّر حالة المهمة إلى «تم»")]
    public void A_new_rule_is_named_after_its_steps_until_someone_names_it(string code, string made)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(null);
        page.Find("#rule-builder").Submit();
        page.Find("#rule-choice-RuleTriggerKindAddedToProjectAny").Click();
        page.Find("#rule-action-0").Click();
        page.Find("#rule-choice-RuleActionKindSetStatus").Click();
        page.Find("#rule-pane select").Change($"{RuleStatuses.Settable.ToList().IndexOf(WorkStatus.Done) + 1}");
        Assert.Equal(made, NameIn(page));
        Assert.Empty(page.FindAll("#rule-builder [role=alert]"));

        page.Find("#rule-name").Change("Mine");
        page.Find("#rule-choice-RuleActionKindMoveToSection").Click();
        Assert.Equal("Mine", NameIn(page));

        page.Find("#rule-name").Change(string.Empty);
        Assert.StartsWith(made.Split(' ')[0], NameIn(page));
    }

    [Theory]
    [InlineData("en", "Always. No conditions.", "2 open tasks match right now. Tasks stay as they are: the rule starts with the next change.", "Choose what is still missing first.")]
    [InlineData("ar", "دائمًا. لا شروط.", "مهمتان مفتوحتان تطابقان الآن. تبقى المهام كما هي: تبدأ القاعدة مع التغيير التالي.", "اختر ما ينقص أولًا.")]
    public void Only_if_takes_the_filter_builder_without_me_and_tells_how_many_tasks_match_now(string code, string always, string matches, string missing)
    {
        UseLanguage(code);
        Server.Answer<IRuleService, RuleMatches>(service => service.CountMatchesAsync(default!, default), new RuleMatches(2));
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([new PersonSummary(SARA, "Sara Haddad", string.Empty)], [], [], [], [], [], [], null));
        IRenderedComponent<RulePage> page = ShowRule(82);
        Assert.Contains(always, page.Find("#rule-conditions").TextContent);
        page.Find("#rule-conditions").Click();
        Assert.Equal(matches, page.Find("#rule-matches").TextContent);

        page.Find("#rule-filter-add").Click();
        page.Find("#rule-filter-add-group").Click();
        PickAssignee(page);
        Assert.Empty(page.FindAll("#rule-matches"));
        page.Find("#rule-filter-0-values-button").Click();
        Assert.Equal([code == "ar" ? "لا أحد" : "Nobody", "Sara Haddad"], page.FindAll("#rule-filter-0-values-menu [role=option]").Select(option => option.TextContent.Trim()));
        page.Find("#rule-builder").Submit();
        Assert.Empty(Saved());
        Assert.Equal(missing, page.Find("#rule-conditions-refusal").TextContent.Trim());

        page.Find($"#rule-filter-0-values-{SARA}").Click();
        page.Find("#rule-filter-g0-remove").Click();
        page.Find("#rule-subtasks").Change(true);
        page.Find("#rule-chained").Change(true);

        RuleMatchForm counted = Server.Sent<IRuleService, RuleMatchForm>(service => service.CountMatchesAsync(default!, default))[^1];
        Assert.Equal((DefaultServerAnswers.LAUNCH, true), (counted.Holder.ProjectId, counted.CanRunOnSubtasks));
        Assert.NotNull(page.Find("#rule-matches"));
        page.Find("#rule-builder").Submit();
        RuleForm sent = Assert.Single(Saved());
        Assert.Equal([$"{SARA}"], Assert.Single(sent.Conditions!.Conditions).Values);
        Assert.Equal((true, true, 4), (sent.CanRunOnSubtasks, sent.CanBeSetOffByRules, sent.Version));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Assignee (still to choose)", "Choose a value for this condition.", "Add a condition to this group, or remove the group.")]
    [InlineData("ar", "المكلَّف (لم يُختر بعد)", "اختر قيمة لهذا الشرط.", "أضف شرطًا إلى هذه المجموعة أو أزلها.")]
    public void A_refused_save_marks_each_unfinished_condition_until_it_is_finished(string code, string told, string unfinished, string empty)
    {
        UseLanguage(code);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([new PersonSummary(SARA, "Sara Haddad", string.Empty)], [], [], [], [], [], [], null));
        IRenderedComponent<RulePage> page = ShowRule(82);
        page.Find("#rule-conditions").Click();
        page.Find("#rule-filter-add").Click();
        page.Find("#rule-filter-add").Click();
        page.Find("#rule-filter-add-group").Click();
        page.Find("#rule-filter-add-group").Click();
        page.Find("#rule-filter-g1-0-remove").Click();
        PickAssignee(page);
        Assert.Equal(told, page.Find("#rule-conditions .rule-condition").TextContent.Trim());
        Assert.Empty(Marks());

        page.Find("#rule-builder").Submit();
        Assert.Equal([("rule-filter-0-refusal", unfinished), ("rule-filter-1-refusal", unfinished), ("rule-filter-g0-0-refusal", unfinished), ("rule-filter-g1-refusal", empty)], Marks());
        Assert.All(Marks(), mark => Assert.Equal(("group", mark.Id), Described(mark.Id!)));
        AssertFitsAPhone(page);

        page.Find("#rule-filter-0-values-button").Click();
        page.Find($"#rule-filter-0-values-{SARA}").Click();
        Assert.Equal((null, null), Described("rule-filter-0-refusal"));
        page.Find("#rule-filter-add").Click();
        Assert.Equal(["rule-filter-1-refusal", "rule-filter-g0-0-refusal", "rule-filter-g1-refusal"], Marks().Select(mark => mark.Id));

        page.Find("#close-rule-pane").Click();
        Assert.Empty(page.FindAll("#rule-filter"));
        page.Find("#rule-conditions").Click();
        Assert.Equal(["rule-filter-1-refusal", "rule-filter-g0-0-refusal", "rule-filter-g1-refusal"], Marks().Select(mark => mark.Id));
        page.Find("#rule-trigger").Click();
        page.Find("#rule-conditions").Click();
        Assert.Equal(["rule-filter-1-refusal", "rule-filter-g0-0-refusal", "rule-filter-g1-refusal"], Marks().Select(mark => mark.Id));

        page.Find("#rule-builder").Submit();
        Assert.Contains("rule-filter-2-refusal", Marks().Select(mark => mark.Id));

        (string? Id, string Text)[] Marks() => page.FindAll("#rule-filter [id$=-refusal]").Select(mark => (mark.Id, mark.TextContent)).ToArray();

        (string? Role, string? DescribedBy) Described(string markId)
        {
            IElement marked = page.Find($"#{markId[..^"-refusal".Length]}");
            return (marked.GetAttribute("role"), marked.GetAttribute("aria-describedby"));
        }
    }

    [Theory]
    [InlineData("en", "Name (still to choose)")]
    [InlineData("ar", "الاسم (لم يُختر بعد)")]
    public void A_condition_on_text_without_a_word_in_it_is_told_as_still_to_choose(string code, string told)
    {
        UseLanguage(code);
        FilterCondition name = new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["-"] };
        Answer(RULES with { Rules = [CLOSING with { Conditions = new FilterGroup { Conditions = [name] } }] });

        Assert.Equal(told, WordsOf(ShowRules().Find("#rules .rule-only-if .rule-condition")));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Only_if_tells_no_number_when_the_matches_cannot_be_counted(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(82);
        page.Find("#rule-conditions").Click();
        Assert.NotNull(page.Find("#rule-matches"));

        Server.Answer<IRuleService, RuleMatches>(service => service.CountMatchesAsync(default!, default), new RuleMatches(null));
        page.Find("#rule-subtasks").Change(true);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#rule-matches")));
        Assert.Empty(page.FindAll(".alert"));
    }

    [Theory]
    [InlineData("en", "Moved to a section", "Set the task to Done", "Skipped: The section was removed.", "Private task", "Action 1", "Deleted task", "Its day came")]
    [InlineData("ar", "نُقلت إلى قسم", "غيّر حالة المهمة إلى «تم»", "تم التخطي: أُزيل القسم.", "مهمة خاصة", "الإجراء 1", "مهمة محذوفة", "حلّ يومها")]
    public async Task Runs_tell_the_task_what_set_the_rule_off_and_each_action_and_follow_live(string code, string cause, string done, string skipped, string hidden, string numbered, string deleted, string day)
    {
        UseLanguage(code);
        RuleRunView open = new(3, NOW, new RuleRunTask(7, "Draw the poster", DefaultServerAnswers.LAUNCH, false, true), RuleTriggerKind.MovedToSection, new ActorSummary(SARA, "Sara Haddad", ActorKind.Person),
        [
            new RuleRunActionView(1, false, new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done), null),
            new RuleRunActionView(2, true, new RuleEffect(RuleActionKind.MoveToSection, null, null), Refusal.UnknownSection),
        ]);
        RuleRunView closed = new(2, NOW, RuleRunTask.PRIVATE, RuleTriggerKind.MovedToSection, null, [new RuleRunActionView(1, false, null, null), new RuleRunActionView(2, true, null, null)]);
        RuleRunView gone = new(1, NOW, RuleRunTask.Deleted(8), RuleTriggerKind.DateComing, null, [new RuleRunActionView(1, false, new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done), null)]);
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(60, [open, closed], RuleChoices.NONE, new SearchNames([])));
        Navigation.NavigateTo(RUNS_ADDRESS);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);

        IElement[] rows = page.FindAll("#rule-runs > li").ToArray();
        Assert.Equal("/projects/1?task=7", rows[0].QuerySelector(".item-name a")!.GetAttribute("href"));
        Assert.Equal($"{cause} Sara Haddad", WordsOf(rows[0].QuerySelector(".run-cause")!));
        Assert.Contains(done, rows[0].QuerySelector(".run-did")!.TextContent);
        Assert.Equal(skipped, rows[0].QuerySelector(".run-skipped")!.TextContent);
        Assert.Equal(hidden, rows[1].QuerySelector(".item-name")!.TextContent.Trim());
        Assert.Contains(numbered, rows[1].QuerySelector(".run-did")!.TextContent);
        AssertFitsAPhone(page);

        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(3, [open, closed, gone], RuleChoices.NONE, new SearchNames([])));
        page.Find("#more-rule-runs").Click();
        Assert.Equal([1, 2], Server.Sent<IRuleService, RuleRunsQuery>(service => service.GetRunsAsync(default!, default)).Select(query => query.Pages));
        IElement last = page.Find("#rule-runs > li:last-child");
        Assert.Equal((deleted, day), (last.QuerySelector(".item-name")!.TextContent.Trim(), WordsOf(last.QuerySelector(".run-cause")!)));
        Assert.Empty(page.FindAll("#more-rule-runs"));

        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [gone], RuleChoices.NONE, new SearchNames([])));
        await Feed.RaiseAsync(new LiveItem(LiveItemKind.RuleRuns, DefaultServerAnswers.LAUNCH));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#rule-runs > li")));
        page.WaitForAssertion(() => Assert.Contains("(1)", page.Find("#rule-runs-tab").TextContent));
        Assert.Single(Server.Sent<IRuleService, long>(service => service.GetRulesAsync(default, default)));
    }

    [Theory]
    [InlineData("en", "Last started", "Stopped: started too often", "Stopped: other rules started it too often after one change.")]
    [InlineData("ar", "آخر محاولة تشغيل", "أُلغي التشغيل: تكرر أكثر من اللازم", "أُلغي التشغيل: كررت قواعد أخرى تشغيل هذه القاعدة أكثر من اللازم بعد تغيير واحد.")]
    public void A_stopped_run_is_marked_in_the_list_and_says_why_among_the_runs(string code, string started, string mark, string reason)
    {
        UseLanguage(code);
        Answer(RULES with { Rules = [CLOSING with { Recent = new RecentRuns(NOW.AddHours(-3), HasLastSkipped: false, 6) { IsLastStopped = true } }] });
        IRenderedComponent<ProjectRulesPage> list = ShowRules();
        Assert.Equal(mark, list.Find($"#rule-stopped-{CLOSES}.badge-warning").TextContent);
        Assert.StartsWith(started, list.Find("#rules .rule-ran").TextContent.Trim());
        Assert.Empty(list.FindAll($"#rule-skipped-{CLOSES}"));
        AssertFitsAPhone(list);

        RuleRunView stopped = new(3, NOW, RuleRunTask.PRIVATE, RuleTriggerKind.StatusSet, null, []) { IsStopped = true };
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [stopped], RuleChoices.NONE, new SearchNames([])));
        Navigation.NavigateTo(RUNS_ADDRESS);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        Assert.Equal(reason, page.Find("#rule-runs .run-did").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only the newest 2 runs are listed.")]
    [InlineData("ar", "لا تُعرض إلا أحدث 2 مرة.")]
    public void Older_runs_are_offered_up_to_a_limit_that_is_told(string code, string newest)
    {
        UseLanguage(code);
        RuleRunView run = new(3, NOW, RuleRunTask.Deleted(8), RuleTriggerKind.DateComing, null, []);
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(9999, [run, run with { Id = 2 }], RuleChoices.NONE, new SearchNames([])));
        Navigation.NavigateTo(RUNS_ADDRESS);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);

        for (int pages = 1; pages < RuleRunsQuery.MAX_PAGES; pages++)
            page.Find("#more-rule-runs").Click();

        Assert.Empty(page.FindAll("#more-rule-runs"));
        Assert.Equal(newest, page.Find("#rule-runs-newest").TextContent);
        Assert.Equal(RuleRunsQuery.MAX_PAGES, Server.Sent<IRuleService, RuleRunsQuery>(service => service.GetRunsAsync(default!, default))[^1].Pages);
    }

    [Theory]
    [InlineData("en", "\u2068Stage\u2069 (removed) : Blocked", "Stage is not \u2068Blocked\u2069 (removed), Ready", "something that was removed is not empty")]
    [InlineData("ar", "\u2068Stage\u2069 (لم يعد موجودًا) : Blocked", "Stage ليس \u2068Blocked\u2069 (لم يعد موجودًا)، Ready", "شيء أُزيل غير فارغ")]
    public void A_condition_on_a_field_or_option_that_was_removed_says_so(string code, string field, string option, string unreadable)
    {
        UseLanguage(code);
        FilterCondition gone = Is(FilterField.CustomField, "Blocked");
        (gone.CustomName, gone.CustomKind, gone.IsUnavailable) = ("Stage", CustomFieldKind.Dropdown, true);
        FilterCondition without = gone.With(FilterOperator.IsNot);
        (without.Values, without.GoneOptions) = (["Blocked", "Ready"], ["Blocked"]);
        FilterCondition unread = new() { Field = FilterField.CustomField, Operator = FilterOperator.IsNotEmpty, IsUnavailable = true };
        Answer(RULES with { Rules = [CLOSING with { Conditions = new FilterGroup { Conditions = [gone, without, unread] } }] });

        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        string[] told = page.FindAll("#rules .rule-only-if > .rule-conditions > .rule-condition").Select(WordsOf).ToArray();
        Assert.Equal(field, told[0]);
        Assert.EndsWith(option, told[1]);
        Assert.EndsWith(unreadable, told[2]);
    }

    [Theory]
    [InlineData("en", "Runs (0)", "No runs in the last 30 days.", "Another name")]
    [InlineData("ar", "مرات التشغيل (0)", "لا تشغيل في آخر 30 يومًا.", "اسم آخر")]
    public void Looking_at_the_runs_keeps_what_was_changed(string code, string tab, string none, string name)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        Assert.Contains("(3)", page.Find("#rule-runs-tab").TextContent);
        Navigation.NavigateTo(RUNS_ADDRESS);
        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#rule-runs-tab").GetAttribute("aria-pressed")));
        page.Find("#rule-tab").Click();
        page.Find("#rule-name").Change(name);

        Assert.Equal(tab, page.Find("#rule-runs-tab").TextContent);
        page.Find("#rule-runs-tab").Click();
        Assert.Equal(none, page.Find("#no-rule-runs").TextContent);
        page.Find("#rule-tab").Click();

        Assert.Equal(name, NameIn(page));
    }

    [Theory]
    [InlineData("en", "Sara Haddad saved this rule", "Save mine over it", "Drop mine and see theirs")]
    [InlineData("ar", "حُفظت هذه القاعدة بواسطة Sara Haddad", "حفظ نسختي فوقه", "ترك نسختي وعرض المحفوظ")]
    public async Task Saving_over_a_rule_someone_saved_meanwhile_asks_each_time(string code, string saved, string mine, string theirs)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        page.Find("#rule-name").Change("Mine");
        Refuse(Refusal.RuleSavedMeanwhile);
        Answer(RULES with { Rules = [CLOSING with { Name = "Theirs", Version = 5 }] });

        page.Find("#rule-builder").Submit();
        page.WaitForAssertion(() => Assert.Contains(saved, page.Find("#rule-saved-meanwhile").TextContent));
        Assert.Equal((mine, theirs), (page.Find("#save-mine").TextContent.Trim(), page.Find("#see-theirs").TextContent.Trim()));
        Answer(RULES with { Rules = [CLOSING with { Name = "Theirs again", Version = 6 }] });
        page.Find("#save-mine").Click();
        page.WaitForAssertion(() => Assert.Equal([4, 5], Saved().Select(form => form.Version)));
        await page.WaitForElement("#see-theirs").ClickAsync();

        Assert.Equal("Theirs again", NameIn(page));
        Assert.Empty(page.FindAll("#rule-saved-meanwhile"));
        page.Find("#rule-name").Change("Mine now");
        Refuse(Refusal.RuleSavedMeanwhile);
        page.Find("#rule-builder").Submit();
        page.WaitForElement("#save-mine");
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(CLOSES, 7));
        Answer(RULES with { Rules = [CLOSING with { Name = "Mine now", Version = 7 }] });
        page.Find("#save-mine").Click();
        page.WaitForElement("#rule-saved");
        Assert.Equal(("Mine now", 6), (Saved()[^1].Name, Saved()[^1].Version));
    }

    [Theory]
    [InlineData("en", "This rule was deleted, so your changes were not saved.")]
    [InlineData("ar", "حُذفت هذه القاعدة، لذا لم تُحفظ تغييراتك.")]
    public void A_rule_deleted_meanwhile_says_so_and_can_be_left(string code, string gone)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        page.Find("#rule-name").Change("Mine");
        Refuse(Refusal.UnknownRule);
        Answer(RULES with { Rules = [] });

        page.Find("#rule-builder").Submit();

        page.WaitForAssertion(() => Assert.Contains(gone, page.Find("#rule-gone").TextContent));
        Assert.Empty(page.FindAll("#rule-builder .form-submit, .toggle[role=switch]"));
        Navigation.NavigateTo("/projects/1/rules");
        Assert.EndsWith("/projects/1/rules", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "It leaves subtasks alone, unless they were added to the project themselves.")]
    [InlineData("ar", "تترك المهام الفرعية، إلا ما أُضيف منها إلى المشروع نفسه.")]
    public void Whoever_only_reads_sees_the_conditions_the_switches_and_the_runs(string code, string subtasks)
    {
        UseLanguage(code);
        Answer(RULES with { CanChange = false });
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);

        Assert.Contains("Sara Haddad", page.Find("#rule-conditions").TextContent);
        Assert.Contains(subtasks, page.Find("#rule-reach").TextContent);
        page.Find("#rule-runs-tab").Click();
        Assert.NotNull(page.Find("#no-rule-runs"));
    }

    [Theory]
    [InlineData("en", "Only those who work on the owning team’s projects change a project’s rules, and only the lead or Dispatchers of the team, or of a team above it, change those of its Intake.")]
    [InlineData("ar", "لا يغيّر قواعد المشروع إلا من يعمل على مشاريع الفريق المالك، ولا يغيّر قواعد طلبات الفريق إلا قائده وموزّعوه، أو قائد فريق أعلى منه أو موزّعوه.")]
    public void Whoever_only_reads_and_opens_a_new_rule_is_told_who_changes_them(string code, string told)
    {
        UseLanguage(code);
        Answer(RULES with { CanChange = false });

        Assert.Equal(told, ShowRule(null).Find("h1").TextContent.Trim());
    }

    private static FilterCondition Is(FilterField field, string value) => new() { Field = field, Operator = FilterOperator.Is, Values = [value] };

    /// <summary>The words of <paramref name="element" /> on one line.</summary>
    private static string WordsOf(IElement element) => string.Join(' ', element.Descendants<IText>().SelectMany(text => text.Data.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).Replace(" ,", ",").Replace(" ،", "،");

    private static string? NameIn(IRenderedComponent<RulePage> page) => page.Find("#rule-name").GetAttribute("value");

    /// <summary>Makes the first condition one about the assignee, among the fields a project's filter offers, which are without the project itself.</summary>
    private static void PickAssignee(IRenderedComponent<RulePage> page)
    {
        List<FilterField> offered = FilterFields.FieldsOf(FilterOf.Tasks).Where(item => item != FilterField.Project).ToList();
        page.Find("#rule-filter-0-field").Change($"{offered.IndexOf(FilterField.Assignee)}");
    }

    private void Answer(ProjectRules rules)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), rules);
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), rules.Choices);
    }

    private void Refuse(Refusal reason) => Server.Refuse<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), reason);

    private IReadOnlyList<RuleForm> Saved() => Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default));

    private IRenderedComponent<ProjectRulesPage> ShowRules() => Render<ProjectRulesPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<RulePage> ShowRule(long? ruleId) =>
        Render<RulePage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.RuleId, ruleId));
}
