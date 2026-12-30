using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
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
    private const long PHASE = 61;
    private const long HOURS = 62;
    private const long NOTE = 63;
    private const long SHIP_BY = 64;
    private const long EFFORT = 65;
    private const long BUILD = 71;
    private const long URGENT = 81;
    private const long PRINT = 91;
    private const long QUEUE = 92;
    private const string HELLO = "Hello [@Mona Al-Saud](hasana:person/41)";

    private static readonly RuleChoices CHOICES = new([], [new PersonSummary(MONA, "Mona Al-Saud", string.Empty), new PersonSummary(SAMI, "سامي ناصر", string.Empty), new PersonSummary(OMAR, "Omar Haddad", string.Empty)],
        [new FilterChoice(ART, "Art")],
        [
            new CustomFieldSummary(PHASE, "Phase", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(BUILD, "Build")]),
            new CustomFieldSummary(HOURS, "Hours", CustomFieldKind.Number, []),
            new CustomFieldSummary(NOTE, "Note", CustomFieldKind.Text, []),
            new CustomFieldSummary(SHIP_BY, "Ship by", CustomFieldKind.Date, []),
            new CustomFieldSummary(EFFORT, "Effort", CustomFieldKind.Duration, []),
        ],
        [new TagSummary(URGENT, "Urgent", default)])
    {
        Projects = [new RuleProject(DefaultServerAnswers.LAUNCH, "Launch", []), new RuleProject(PRINT, "Print", [new RuleSection(QUEUE, "Queue")])],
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

        page.Find("#rule-action-to-team").Click();
        Assert.Empty(page.FindAll("#rule-action-0-hint"));
        Pick(page, ("team", "Art"));
        Assert.Equal(team, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.Assign) with { TeamId = ART }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData(RuleActionKind.Assign, "rule-action-person")]
    [InlineData(RuleActionKind.AddSubtasks, "rule-subtask-0-person")]
    public void A_person_picked_again_is_sent_as_chosen_and_one_left_alone_is_not(RuleActionKind kind, string picker)
    {
        UseLanguage("en");
        Answer(RuleEffect.Of(kind) with { PersonId = kind == RuleActionKind.Assign ? MONA : null, NewTasks = kind == RuleActionKind.Assign ? null : RuleNewTasks.Of([new RuleNewTask("Test", MONA, null, null)]) });
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));
        page.Find("#rule-name").Change("Hand over");
        Save(page);
        Assert.Empty(ChosenLast());

        page.Find("#rule-action-0").Click();
        page.Find($"#{picker}").Click();
        page.FindAll($"#{picker}-options .picker-option").Single(option => option.TextContent.Trim() == "Mona Al-Saud").Click();
        Save(page);

        Assert.Equal([MONA], ChosenLast());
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

        page.Pick("rule-action-followers", 2);
        page.Find("#rule-action-following-Requester").Change(true);

        Assert.Contains(sentence, page.Find("#rule-action-0").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddFollowers) with { People = RulePeople.Of([OMAR]), Roles = RuleRoles.Requester }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Set the field “Phase” to “Build”", "Set the field “Hours” to 2.5", "Set the field “Note” to “Ready”")]
    [InlineData("ar", "حدِّد الحقل «Phase» بالقيمة «Build»", "حدِّد الحقل «Hours» بالقيمة ", "حدِّد الحقل «Note» بالقيمة «Ready»")]
    public void A_field_is_set_to_a_value_of_its_kind(string code, string option, string number, string text)
    {
        UseLanguage(code);
        RuleEffect set = RuleEffect.Of(RuleActionKind.SetField);
        IRenderedComponent<RulePage> page = OpenAction("SetField");
        Pick(page, ("field", "Phase"));
        page.Find("#rule-action-option").Change("1");
        AssertDoes(page, option);
        Assert.Equal(set with { FieldId = PHASE, Value = new FieldAnswer(null, null, BUILD, null, null) }, Save(page));

        Pick(page, ("field", "Hours"));
        page.Find("#rule-action-number").Change("2.5");
        AssertDoes(page, number);
        Assert.Equal(set with { FieldId = HOURS, Value = new FieldAnswer(null, 2.5m, null, null, null) }, Save(page));

        Pick(page, ("field", "Note"));
        page.Find("#rule-action-text").Change("Ready");
        AssertDoes(page, text);
        Assert.Equal(set with { FieldId = NOTE, Value = new FieldAnswer("Ready", null, null, null, null) }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Set the field “Ship by” to", "Set the field “Effort” to 1h 30m")]
    [InlineData("ar", "حدِّد الحقل «Ship by» بالقيمة", "حدِّد الحقل «Effort» بالقيمة 1 س 30 د")]
    public void A_field_is_set_to_a_day_or_a_duration(string code, string date, string duration)
    {
        UseLanguage(code);
        RuleEffect set = RuleEffect.Of(RuleActionKind.SetField);
        IRenderedComponent<RulePage> page = OpenAction("SetField");
        Pick(page, ("field", "Ship by"));
        page.Find("#rule-action-day").Click();
        IElement day = page.FindAll("[data-date]:not([disabled])")[^1];
        DateOnly picked = DateOnly.Parse(day.GetAttribute("data-date")!, CultureInfo.InvariantCulture);
        day.Click();
        AssertDoes(page, date);
        Assert.Equal(set with { FieldId = SHIP_BY, Value = default(FieldAnswer) with { Date = picked } }, Save(page));

        Pick(page, ("field", "Effort"));
        page.Find("#rule-action-duration").Change("90m");
        AssertDoes(page, duration);
        Assert.Equal(set with { FieldId = EFFORT, Value = default(FieldAnswer) with { Seconds = 5400 } }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Clear the field “Note”", "Remove the tag “Urgent”")]
    [InlineData("ar", "امسح الحقل «Note»", "أزل الوسم «Urgent»")]
    public void A_field_to_clear_and_a_tag_are_picked_by_name(string code, string cleared, string removed)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("ClearField");
        Pick(page, ("field", "Note"));
        Assert.Empty(page.FindAll("#rule-action-text"));
        AssertDoes(page, cleared);
        Assert.Equal(RuleEffect.Of(RuleActionKind.ClearField) with { FieldId = NOTE }, Save(page));

        page.Find("#rule-choice-RuleActionKindRemoveTag").Click();
        Pick(page, ("tag", "Urgent"));
        AssertDoes(page, removed);
        Assert.Equal(RuleEffect.Of(RuleActionKind.RemoveTag) with { TagId = URGENT }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Set the due date to the day the rule runs", "Move the due date 1 day later", "Move the due date 2 working days later", "Moving the due date later counts as a push.", "Only for tasks without a Requester")]
    [InlineData("ar", "حدِّد تاريخ الاستحقاق في يوم تشغيل القاعدة", "أخِّر تاريخ الاستحقاق بمقدار يوم واحد", "أخِّر تاريخ الاستحقاق بمقدار يومي عمل", "ويُحسب تأخير تاريخ الاستحقاق تأجيلًا.", "للمهام التي ليس لها طالب فقط")]
    public void A_date_is_set_from_the_day_the_rule_runs_or_moved_from_where_it_is(string code, string set, string moved, string workingDays, string push, string requested)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("SetDate");
        AssertDoes(page, set);
        Assert.Contains(push, page.Find("#rule-action-0-hint").TextContent);

        page.Find("#rule-action-from").Change("1");
        AssertDoes(page, moved);
        Assert.Equal(2, page.FindAll("#rule-action-side option").Count);

        page.Find("#rule-action-count").Change("2");
        page.Find("#rule-action-unit").Change("1");
        AssertDoes(page, workingDays);
        Assert.Equal(RuleEffect.Of(RuleActionKind.SetDate) with { Date = RuleDate.Due, CountedFrom = RuleDate.Due, Day = new RuleDay(2, RuleDayUnit.WorkingDays) }, Save(page));

        page.Find("#rule-choice-RuleActionKindClearDate").Click();
        page.Find("#rule-action-date").Change("2");
        Assert.Contains(requested, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.ClearDate) with { Date = RuleDate.Requested }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only for tasks of the team that owns this project, or of no team.", "Moving the due date later counts as a push.", "A task without a due date is skipped.")]
    [InlineData("ar", "للمهام المُسنَدة إلى الفريق المالك لهذا المشروع أو غير المُسنَدة إلى فريق فقط.", "ويُحسب تأخير تاريخ الاستحقاق تأجيلًا.", "وتُتخطّى المهمة التي ليس لها تاريخ استحقاق.")]
    public void Only_setting_the_Due_date_tells_of_pushes_and_only_setting_the_Start_date_that_it_needs_a_Due_date(string code, string team, string push, string skipped)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("SetDate");
        Assert.Equal($"{team} {push}", Hint());
        page.Find("#rule-action-date").Change("1");
        Assert.Equal($"{team} {skipped}", Hint());

        page.Find("#rule-choice-RuleActionKindClearDate").Click();
        Assert.Equal(team, Hint());
        page.Find("#rule-action-date").Change("1");
        Assert.Equal(team, Hint());
        AssertFitsAPhone(page);

        string Hint() => page.Find("#rule-action-0-hint").TextContent;
    }

    [Theory]
    [InlineData("en", "Add the task to “Queue” in the project “Print”")]
    [InlineData("ar", "أضف المهمة إلى القسم «Queue» في المشروع «Print»")]
    public void Another_project_of_the_team_is_picked_with_a_section(string code, string sentence)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("AddToProject");
        page.Find("#rule-action-project").Click();
        Assert.Equal(["Print"], page.FindAll("#rule-action-project-options .picker-option").Select(option => option.TextContent.Trim()));
        page.Find("#rule-action-project").Click();

        Pick(page, ("project", "Print"));
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT }, Save(page));
        page.Find("#rule-action-project-section").Change("1");

        AssertDoes(page, sentence);
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT, SectionId = QUEUE }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose a section")]
    [InlineData("ar", "اختر قسمًا")]
    public void A_removed_section_is_asked_for_again_and_may_be_left_out(string code, string ask)
    {
        UseLanguage(code);
        Answer(RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT, SectionId = UNSEEN });
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));
        page.Find("#rule-action-0").Click();
        IElement section = page.Find("#rule-action-project-section");
        Assert.Equal((3, ask), (section.Children.Length, section.Children[0].TextContent));

        section.Change("1");

        Assert.Equal(2, page.Find("#rule-action-project-section").Children.Length);
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT }, Save(page));
    }

    [Theory]
    [InlineData("en", "Add subtasks: “Test: {task name}” (for the team “Art”, due in 3 days), “Ship”", "Assignee")]
    [InlineData("ar", "أضف مهام فرعية: «Test: {اسم المهمة}» (مُسنَدة إلى الفريق «Art»، تُستحق بعد 3 أيام)، «Ship»", "المُسنَد إليه")]
    public void Subtasks_are_named_assigned_and_dated(string code, string sentence, string label)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("AddSubtasks");
        page.Find("#rule-subtask-0-name").Change("Test:");
        page.Find("#rule-subtask-0-insert").Click();
        Assert.Empty(page.FindAll("#rule-subtask-0-insert"));
        page.Find("#rule-subtask-0-to-team").Click();
        page.Find("#rule-subtask-0-team").Click();
        page.Find("#rule-subtask-0-team-options .picker-option").Click();
        page.Find("#rule-subtask-0-due-side").Change("2");
        page.Find("#rule-subtask-0-due-count").Change("3");
        page.Find("#rule-add-subtask").Click();
        page.Find("#rule-subtask-1-name").Change("Pack");
        page.Find("#rule-add-subtask").Click();
        page.Find("#rule-subtask-2-name").Change("Ship");
        page.Find("#rule-subtask-1-remove").Click();

        Assert.Equal(label, page.Find("#rule-subtask-0-to").ParentElement!.QuerySelector(".label")!.TextContent);
        AssertDoes(page, sentence);
        RuleNewTasks made = RuleNewTasks.Of([new RuleNewTask("Test: {task}", null, ART, new RuleDay(3, RuleDayUnit.Days)), new RuleNewTask("Ship", null, null, null)])!;
        Assert.Equal(RuleEffect.Of(RuleActionKind.AddSubtasks) with { NewTasks = made }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Create the task “Check {task name}” in the project “Launch”", "becomes the Requester of the new one.", "{task name}")]
    [InlineData("ar", "أنشئ المهمة «Check {اسم المهمة}» في المشروع «Launch»", "طالب المهمة الجديدة.", "{اسم المهمة}")]
    public void A_separate_task_is_named_in_a_project_of_the_team(string code, string sentence, string hint, string place)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("CreateTask");
        Pick(page, ("project", "Launch"));
        Assert.Empty(page.FindAll("#rule-action-0-hint"));
        page.Find("#rule-new-task-name").Change($"Check {place}");

        AssertDoes(page, sentence);
        Assert.EndsWith(hint, page.Find("#rule-action-0-hint").TextContent);
        Assert.Equal(RuleEffect.Of(RuleActionKind.CreateTask) with { ProjectId = DefaultServerAnswers.LAUNCH, NewTasks = RuleNewTasks.Of([new RuleNewTask("Check {task}", null, null, null)]) }, Save(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Every_reason_a_new_action_is_skipped_for_has_words(string code)
    {
        UseLanguage(code);
        IStringLocalizer<Strings> words = Services.GetRequiredService<IStringLocalizer<Strings>>();

        Assert.All([Refusal.RuleProjectOfOtherTeam, Refusal.RuleDateMissing, Refusal.TaskNeedsAHome, Refusal.DueDateNotAllowed, Refusal.UnknownOption, Refusal.FieldNotOnTask, Refusal.TagNotOffered],
            reason => Assert.False(words[$"RuleSkipped{reason}"].ResourceNotFound));
        Assert.All([Refusal.RuleProjectOfOtherTeam, Refusal.RuleDateMissing], reason => Assert.False(words[$"Refusal{reason}"].ResourceNotFound));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_kind_of_action_is_offered_and_asks_for_what_it_names(string code)
    {
        UseLanguage(code);
        IStringLocalizer<Strings> words = Services.GetRequiredService<IStringLocalizer<Strings>>();
        IRenderedComponent<RulePage> page = OpenAction("SetStatus");

        foreach (RuleActionKind kind in RuleHolder.PROJECT_ACTIONS)
        {
            LocalizedString offer = words[$"RuleActionKind{kind}"];
            Assert.False(offer.ResourceNotFound, offer.Name);
            page.Find($"#rule-choice-{offer.Name}").Click();
            Assert.Equal(kind == RuleActionKind.RemoveFromProject ? 0 : 1, page.FindAll("#rule-choice-details").Count);
            Assert.Equal("true", page.Find($"#rule-choice-{offer.Name}").GetAttribute("aria-pressed"));
            if (kind is not (RuleActionKind.SetDate or RuleActionKind.ClearDate or RuleActionKind.RemoveFromProject))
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
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [run], names, new SearchNames([])));

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));
        page.Find("#rule-runs-tab").Click();

        Assert.Equal(skipped, page.FindAll(".run-skipped").Select(reason => reason.TextContent));
        string told = page.Find(".run-did").TextContent;
        Assert.Contains("Huda Karim", told);
        Assert.Contains("Hi there", told);
    }

    [Theory]
    [InlineData("en", "Added without a mention: the task had nobody to mention.")]
    [InlineData("ar", "أُضيف دون إشارة إلى أحد: لم يكن في المهمة من يُشار إليه.")]
    public void A_run_notes_that_a_comment_it_added_mentions_nobody(string code, string note)
    {
        UseLanguage(code);
        RuleEffect comments = RuleEffect.Of(RuleActionKind.AddComment) with { Comment = "Hi", Roles = RuleRoles.Assignee };
        Answer(comments);
        RuleRunView run = new(3, new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), RuleRunTask.PRIVATE, RuleTriggerKind.StatusSet, null,
            [new RuleRunActionView(1, false, comments, null) { Note = RuleRunNote.NobodyMentioned }, new RuleRunActionView(2, false, comments, null)]);
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [run], RuleChoices.NONE, new SearchNames([])));

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, 1));
        page.Find("#rule-runs-tab").Click();

        Assert.Equal(note, Assert.Single(page.FindAll(".run-note")).TextContent);
        Assert.Empty(page.FindAll(".run-skipped"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A rule")]
    [InlineData("ar", "إجراء تلقائي")]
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
        yield return (comment with { Comment = HELLO }, "Add the comment “Hello @Mona Al-Saud”", "أضف التعليق «Hello @Mona Al-Saud»");
        yield return (comment with { Comment = HELLO, Roles = RuleRoles.Requester }, "Add the comment “Hello @Mona Al-Saud” and mention the Requester", "أضف التعليق «Hello @Mona Al-Saud» مع الإشارة إلى طالب المهمة");
        yield return (follow with { People = RulePeople.Of([MONA, SAMI]), Roles = RuleRoles.Assignee }, "Add followers: Mona Al-Saud, سامي ناصر, the assignee", "أضف متابعين: Mona Al-Saud، سامي ناصر، المُسنَد إليه");
        yield return (follow with { People = RulePeople.Of([UNSEEN]) }, "Add followers: something that was removed", "أضف متابعين: شيء أُزيل");
        RuleEffect field = RuleEffect.Of(RuleActionKind.SetField);
        RuleEffect date = RuleEffect.Of(RuleActionKind.SetDate) with { Date = RuleDate.Due };
        yield return (field with { FieldId = PHASE }, "Set the field “Phase” to something that was removed", "حدِّد الحقل «Phase» بالقيمة شيء أُزيل");
        yield return (RuleEffect.Of(RuleActionKind.AddTag) with { TagId = URGENT }, "Add the tag “Urgent”", "أضف الوسم «Urgent»");
        yield return (RuleEffect.Of(RuleActionKind.RemoveTag) with { TagId = UNSEEN }, "Remove a tag that is off the project's list", "أزل وسم ليس في قائمة المشروع");
        yield return (date with { CountedFrom = RuleDate.Start, Day = new RuleDay(3, RuleDayUnit.WorkingDays) }, "Set the due date to 3 working days after the start date", "حدِّد تاريخ الاستحقاق بعد 3 أيام عمل من تاريخ البدء");
        yield return (date with { CountedFrom = RuleDate.Requested, Day = new RuleDay(-1, RuleDayUnit.Days) }, "Set the due date to 1 day before the requested date", "حدِّد تاريخ الاستحقاق قبل يوم واحد من التاريخ المطلوب");
        yield return (date with { CountedFrom = RuleDate.Due, Day = new RuleDay(-2, RuleDayUnit.Days) }, "Move the due date 2 days earlier", "قدِّم تاريخ الاستحقاق بمقدار يومين");
        yield return (RuleEffect.Of(RuleActionKind.ClearDate) with { Date = RuleDate.Start }, "Clear the start date", "امسح تاريخ البدء");
        yield return (RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT }, "Add the task to the project “Print”", "أضف المهمة إلى المشروع «Print»");
        yield return (RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = PRINT, SectionId = UNSEEN }, "Add the task to the project “Print”, in a section that was removed", "أضف المهمة إلى المشروع «Print»، في قسم أُزيل");
        yield return (RuleEffect.Of(RuleActionKind.RemoveFromProject), "Remove the task from this project", "أزل المهمة من هذا المشروع");
        RuleNewTasks made = RuleNewTasks.Of([new RuleNewTask("Test: {task}", MONA, null, RuleDay.ON_THE_DATE)])!;
        yield return (RuleEffect.Of(RuleActionKind.CreateTask) with { ProjectId = PRINT, SectionId = QUEUE, NewTasks = made },
            "Create the task “Test: {task name}” (for Mona Al-Saud, due the same day) in “Queue” in the project “Print”",
            "أنشئ المهمة «Test: {اسم المهمة}» (مُسنَدة إلى Mona Al-Saud، تُستحق في اليوم نفسه) في القسم «Queue» في المشروع «Print»");
    }

    /// <summary>Picks the item with a name in the picker of one part of the action.</summary>
    private static void Pick(IRenderedComponent<RulePage> page, (string Part, string Name) item)
    {
        page.Find($"#rule-action-{item.Part}").Click();
        page.FindAll($"#rule-action-{item.Part}-options .picker-option").Single(option => option.TextContent.Trim() == item.Name).Click();
    }

    private static void AssertDoes(IRenderedComponent<RulePage> page, string sentence) => Assert.Contains(sentence, page.Find("#rule-action-0").TextContent);

    private void Answer(params RuleEffect[] effects) => Answer(canChange: true, effects);

    private void Answer(bool canChange, params RuleEffect[] effects)
    {
        RuleView[] rules = effects.Length == 0 ? [] : [new RuleView(1, "Act", IsOn: true, new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null), effects)];
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", canChange, IsPaused: false, CHOICES, rules));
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

    /// <summary>The people chosen anew in the Rule that was last sent.</summary>
    private IReadOnlyCollection<long> ChosenLast() => Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))[^1].ChosenPersonIds();

    /// <summary>Saves the Rule and answers what the action that was sent does.</summary>
    private RuleEffect Save(IRenderedComponent<RulePage> page)
    {
        page.Find("#rule-builder").Submit();
        return Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))[^1].Actions[0].ToEffect()!.Value;
    }
}
