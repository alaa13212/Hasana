using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Linking questions to what their answers fill, asking for what nothing fills, and naming the task.</summary>
public sealed class FormLinkMakingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const long BRAND = 11;
    private const long CHANNEL = 12;
    private const long WIDTH = 13;
    private const long MADE = 14;
    private const long URGENT = 91;
    private const long RETIRED = 92;

    private static readonly FormProject LAUNCH = new(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true);

    private static readonly CustomFieldSummary BRAND_FIELD = new(BRAND, "Brand", CustomFieldKind.Text, []);

    private static readonly CustomFieldSummary CHANNEL_FIELD = new(CHANNEL, "Channel", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(121, "Web"), new CustomFieldOptionSummary(122, "App")]);

    private static readonly FormTaskPlaces PLACES = new([BRAND_FIELD, CHANNEL_FIELD, new CustomFieldSummary(WIDTH, "Width", CustomFieldKind.Number, [])],
        [new FormTag(URGENT, "Urgent", IsListed: true), new FormTag(RETIRED, "Old", IsListed: false)], CanAddFields: true);

    /// <summary>What names the task, a short text, a long one, a single choice, yes or no for Print, none of them linked.</summary>
    private static readonly FormBuilderView BANNER_FORM = new(BANNER, LAUNCH, "Banner request", string.Empty, string.Empty, FormAudience.Nobody,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.ShortText, FormAnswerPlace.Unlinked, "Which brand?", string.Empty, IsRequired: false),
        new FormQuestionView(3, FormQuestionKind.LongText, FormAnswerPlace.Unlinked, "Tell us more", string.Empty, IsRequired: false),
        new FormQuestionView(4, FormQuestionKind.SingleChoice, FormAnswerPlace.Unlinked, "Which channel?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(41, "App"), new FormOptionView(42, "Print")],
        },
        new FormQuestionView(5, FormQuestionKind.YesNo, FormAnswerPlace.Unlinked, "New screen?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(51, string.Empty, true), new FormOptionView(52, string.Empty, false)],
            ShownFor = [42],
        },
    ], "When do you need it?")
    {
        NameQuestion = "What is it?",
        Places = PLACES,
    };

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _changes = new();

    public FormLinkMakingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(_changes);
        Answer(BANNER_FORM);
        Server.Answer<IFormService, FormContentForm, SavedForm>(service => service.SaveFormAsync(default!, default),
            content => new SavedForm(content.Saves + 1, content.Questions.Select((question, place) => new SavedFormQuestion(question.Id ?? 100 + place, new Dictionary<Guid, long>())).ToList()));
        Server.Answer<ICustomFieldService, long>(service => service.CreateCustomFieldAsync(default!, default), MADE);
    }

    [Theory]
    [InlineData("en", "Description, under its question", "Description, at the top", "Field: Brand")]
    [InlineData("ar", "الوصف، تحت سؤالها", "الوصف، في أعلاه", "الحقل: Brand")]
    public void An_answer_is_linked_to_the_description_or_to_a_field_of_its_kind(string code, string unlinked, string description, string brand)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-question-1").Click();
        Assert.Equal([unlinked, brand], Offered());
        page.Find("#question-link").Change("1");
        page.Find("#form-question-2").Click();
        Assert.Equal([unlinked, description], Offered());
        page.Find("#question-link").Change("1");

        Assert.Equal("Which brand?", page.Find($"#form-task-field-{BRAND}").TextContent.Trim());
        Assert.Empty(page.FindAll("#private-answers-written"));
        Assert.Contains(brand, WithoutIsolates(page.Find("#form-questions > li:nth-child(2)").TextContent));
        IReadOnlyList<FormQuestionForm> saved = Save(page).Questions;
        Assert.Equal((FormAnswerPlace.CustomField, BRAND), (saved[1].Fills, saved[1].CustomFieldId));
        Assert.Equal((FormAnswerPlace.Description, null), (saved[2].Fills, saved[2].CustomFieldId));
        AssertFitsAPhone(page);

        IEnumerable<string> Offered() => page.FindAll("#question-link option").Select(option => option.TextContent);
    }

    [Theory]
    [InlineData("en", "These now always show, because every option they depended on is gone: New screen?")]
    [InlineData("ar", "تظهر هذه الآن دائمًا، لأن كل الخيارات التي اعتمدت عليها أُزيلت: New screen?")]
    public void A_single_choice_linked_to_a_Dropdown_offers_its_options_which_are_not_changed_here(string code, string lost)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-3").Click();

        page.Find("#question-link").Change("1");

        Assert.Equal(["Web", "App"], page.FindAll("#question-fixed-options li > span").Select(option => option.TextContent));
        Assert.Empty(page.FindAll("#question-options-add, #question-options-0"));
        Assert.Equal(lost, Flat(page.Find("#conditions-gone").TextContent).Trim());
        FormQuestionForm saved = Save(page).Questions[3];
        Assert.Equal([("Web", null, 121L), ("App", 41L, 122L)], saved.Options.Select(option => (option.Name, option.Id, option.FieldOptionId!.Value)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose the field's option for yes and the one for no.")]
    [InlineData("ar", "اختر خيار الحقل لإجابة «نعم» وخياره لإجابة «لا».")]
    public void Yes_and_no_each_name_an_option_of_the_Dropdown(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-4").Click();
        page.Find("#question-link").Change("1");
        page.Find("#question-options-0").Change("1");
        _elements.Focused.Clear();

        page.Find("#form-builder").Submit();

        Assert.Empty(Saved());
        Assert.Equal(refused, page.Find("#question-options-refusal").TextContent);
        Assert.Equal(["question-options-0"], _elements.Focused);
        page.Find("#question-options-1").Change("2");
        Assert.Equal([121L, 122L], Save(page).Questions[4].Options.Select(option => option.FieldOptionId!.Value));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Tag that “App” adds", "No tag", "Old (off the project's list)")]
    [InlineData("ar", "الوسم الذي يضيفه «App»", "بلا وسم", "Old (ليس في قائمة المشروع)")]
    public void An_option_adds_a_Tag_and_one_off_the_list_stays_named_where_it_is_picked(string code, string label, string none, string old)
    {
        UseLanguage(code);
        FormQuestionView choice = BANNER_FORM.Questions[3];
        Answer(BANNER_FORM with { Questions = [BANNER_FORM.Questions[0], choice with { Options = [choice.Options[0], choice.Options[1] with { TagId = RETIRED }] }] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();

        Assert.Equal(label, WithoutIsolates(page.Find("label:has(#question-options-0-tag) .label").TextContent));
        Assert.Equal([none, "Urgent"], page.FindAll("#question-options-0-tag option").Select(option => option.TextContent));
        Assert.Equal([none, "Urgent", old], page.FindAll("#question-options-1-tag option").Select(option => option.TextContent));
        Assert.Equal("Which channel?", page.Find("#form-task-tags .form-filler").TextContent.Trim());
        Assert.Equal(code == "ar" ? "وسم مفقود" : "A tag is missing", page.Find("#form-tag-missing").TextContent);
        Assert.Empty(page.FindAll("#ask-tags"));
        Assert.Equal(code == "ar" ? "وسم مفقود" : "A tag is missing", page.Find("#form-questions .field-missing").TextContent);
        page.Find("#question-options-0-tag").Change("1");

        Assert.Equal("Which channel?", page.Find("#form-task-tags .form-filler").TextContent.Trim());
        Assert.Equal(code == "ar" ? "وسم مفقود" : "A tag is missing", page.Find("#form-tag-missing").TextContent);
        Assert.Equal([URGENT, RETIRED], Save(page).Questions[1].Options.Select(option => option.TagId!.Value));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A field is missing", "“Brand” is off the project's list, so the answers go into the description.")]
    [InlineData("ar", "حقل مفقود", "«Brand» ليس في قائمة المشروع، لذا تُكتب الإجابات في الوصف.")]
    public void A_question_whose_field_left_the_list_says_so_until_the_field_is_back(string code, string missing, string explained)
    {
        UseLanguage(code);
        FormBuilderView linked = BANNER_FORM with { Questions = [BANNER_FORM.Questions[0], BANNER_FORM.Questions[1] with { Fills = FormAnswerPlace.CustomField, CustomFieldId = BRAND }] };
        Answer(linked with { Places = PLACES with { Fields = [BRAND_FIELD with { IsListed = false }, CHANNEL_FIELD] } });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();

        Assert.Equal(missing, page.Find("#form-questions .field-missing").TextContent);
        Assert.StartsWith($"{missing} {explained}", Flat(page.Find("#question-field-missing").TextContent).Trim());
        Assert.Contains("Which brand?", page.Find("#form-task-description").TextContent);
        Assert.Empty(page.FindAll($"#form-task-field-{BRAND}"));
        AssertFitsAPhone(page);

        Answer(linked);
        page.Find("#form-builder").Submit();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".field-missing, #question-field-missing")));
        Assert.Equal(BRAND, Assert.Single(Saved()).Questions[1].CustomFieldId);
    }

    [Theory]
    [InlineData("en", "A field is missing")]
    [InlineData("ar", "حقل مفقود")]
    public void The_list_of_forms_marks_the_one_with_a_missing_field(string code, string missing)
    {
        UseLanguage(code);
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default),
            new ProjectForms(LAUNCH, CanChange: true, [new FormSummary(BANNER, "Banner", FormAudience.Organisation, HasMissingField: true), new FormSummary(72, "Video", FormAudience.Organisation)]));

        IRenderedComponent<ProjectFormsPage> page = Render<ProjectFormsPage>(parameters => parameters.Add(forms => forms.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(missing, page.Find($"#form-missing-field-{BANNER}").TextContent);
        Assert.Empty(page.FindAll("#form-missing-field-72"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Ask for it", "Ask for it: Channel")]
    [InlineData("ar", "اسأل عنه", "اسأل عنه: Channel")]
    public void Ask_for_it_adds_a_question_linked_to_the_place_nothing_fills(string code, string ask, string named)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Equal((ask, named), (page.Find($"#ask-field-{CHANNEL}").TextContent.Trim(), WithoutIsolates(page.Find($"#ask-field-{CHANNEL}").GetAttribute("aria-label")!)));

        page.Find($"#ask-field-{CHANNEL}").Click();
        Assert.Equal("Channel", page.Find("#question-label").GetAttribute("value"));
        page.Find($"#ask-field-{WIDTH}").Click();
        page.Find("#ask-tags").Click();
        page.Find("#question-label").Change("What fits it?");
        page.Find("#ask-description").Click();
        page.Find("#question-label").Change("Describe it");
        page.Find("#ask-requested-date").Click();
        page.Find("#ask-attachments").Click();
        page.Find("#question-label").Change("Any files?");

        Assert.Equal([$"ask-field-{BRAND}"], page.FindAll("#form-task [id^=ask-]").Select(button => button.Id));
        Assert.Equal(
        [
            (FormQuestionKind.SingleChoice, FormAnswerPlace.CustomField, CHANNEL, "Web App"),
            (FormQuestionKind.Number, FormAnswerPlace.CustomField, WIDTH, string.Empty),
            (FormQuestionKind.MultipleChoice, FormAnswerPlace.Unlinked, 0, "Urgent"),
            (FormQuestionKind.LongText, FormAnswerPlace.Description, 0, string.Empty),
            (FormQuestionKind.Date, FormAnswerPlace.RequestedDate, 0, string.Empty),
            (FormQuestionKind.Files, FormAnswerPlace.Attachments, 0, string.Empty),
        ], Save(page).Questions.Skip(5).Select(question => (question.Kind, question.Fills, question.CustomFieldId ?? 0, string.Join(' ', question.Options.Select(option => option.Name)))));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "The first of these that is answered fills it.")]
    [InlineData("ar", "تملؤه أول إجابة من هذه الأسئلة")]
    public void Several_questions_may_fill_one_place_and_the_task_says_which_counts(string code, string first)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find($"#ask-field-{BRAND}").Click();
        Assert.DoesNotContain(first, page.Find("#form-task").TextContent);

        page.Find("#form-question-1").Click();
        page.Find("#question-link").Change("1");

        Assert.Equal(["Which brand?", "Brand"], page.FindAll($"#form-task-field-{BRAND} .form-filler").Select(filler => filler.TextContent.Trim()));
        Assert.Contains(first, page.Find($"#form-task-field-{BRAND}").TextContent);
    }

    [Theory]
    [InlineData("en", "New field from this question", "Yes", "No")]
    [InlineData("ar", "حقل جديد من هذا السؤال", "نعم", "لا")]
    public void A_new_field_is_made_from_a_question_and_linked_to_it(string code, string words, string yes, string no)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-4").Click();
        Assert.Equal(words, page.Find("#new-field-open").TextContent.Trim());
        Assert.Null(page.Find("#new-field").Closest("#form-builder"));

        page.Find("#new-field-open").Click();
        Assert.Equal(["New screen?", yes, no], page.FindAll("#new-field-name, #new-field-options-0, #new-field-options-1").Select(answer => answer.GetAttribute("value")));
        Assert.Empty(page.FindAll("#new-field-kind"));
        CustomFieldSummary made = new(MADE, "New screen?", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(141, yes), new CustomFieldOptionSummary(142, no)]);
        Answer(BANNER_FORM with { Places = PLACES with { Fields = [.. PLACES.Fields, made] } });
        page.Find("#new-field-form").Submit();

        Assert.Equal(DefaultServerAnswers.LAUNCH, Assert.Single(Server.Sent<ICustomFieldService, NewCustomFieldForm>(service => service.CreateCustomFieldAsync(default!, default))).ProjectId);
        page.WaitForAssertion(() => Assert.Equal("New screen?", page.Find($"#form-task-field-{MADE}").TextContent.Trim()));
        Assert.Empty(page.FindAll("#new-field-open"));
        FormQuestionForm saved = Save(page).Questions[4];
        Assert.Equal(MADE, saved.CustomFieldId);
        Assert.Equal([141L, 142L], saved.Options.Select(option => option.FieldOptionId!.Value));
    }

    [Fact]
    public void Whoever_may_not_add_fields_is_not_offered_a_new_one()
    {
        Answer(BANNER_FORM with { Places = PLACES with { CanAddFields = false } });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-question-1").Click();

        Assert.NotEmpty(page.FindAll("#question-link"));
        Assert.Empty(page.FindAll("#new-field-open, #new-field"));
    }

    [Theory]
    [InlineData("en", "The answer to “What do you need?” names the task.", "Name of the form", "Sender's name")]
    [InlineData("ar", "إجابة «What do you need?» هي اسم المهمة.", "اسم النموذج", "اسم المرسل")]
    public async Task The_name_is_put_together_from_parts_that_are_added_moved_and_removed(string code, string named, string formName, string sender)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#change-task-name").Click();
        Assert.Equal(named, page.Find("#form-named-by").TextContent);

        page.Find("#form-naming").Change("1");
        Assert.Equal([formName, "What do you need?"], Parts());
        page.Find("#add-name-part").Click();
        Assert.Contains("add-name-part-menu", _elements.Shown);
        Assert.Equal(["Which brand?", "Which channel?", "New screen?", sender], page.FindAll("#add-name-part-menu button").Select(part => part.TextContent.Trim()));
        page.Find("#add-name-part-3").Click();
        page.Find("#name-part-2-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        Assert.Equal([formName, sender, "What do you need?"], Parts());
        Assert.Equal("name-part-1-handle", _elements.Focused[^1]);
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(2, null, 1)));
        Assert.Equal(["What do you need?", formName, sender], Parts());
        page.Find("#name-part-1-remove").Click();
        AssertFitsAPhone(page);

        FormContentForm saved = Save(page);
        Assert.True(saved.IsNamedByPattern);
        Assert.Equal([new FormNamePartForm(FormNamePartKind.Answer, saved.Questions[0].Key), new FormNamePartForm(FormNamePartKind.Sender)], saved.NameParts);
        Assert.Equal(FormAnswerPlace.Unlinked, saved.Questions[0].Fills);

        IEnumerable<string> Parts() => page.FindAll("#name-parts li > span").Select(part => part.TextContent);
    }

    [Fact]
    public void Going_back_to_a_question_that_names_the_task_adds_one_when_no_other_fits()
    {
        Answer(BANNER_FORM with
        {
            Questions = [new FormQuestionView(9, FormQuestionKind.Number, FormAnswerPlace.Unlinked, "How many?", string.Empty, IsRequired: false)],
            IsNamedByPattern = true,
            NameParts = [new FormNamePartView(FormNamePartKind.Answer, 9)],
        });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Contains("How many?", page.Find("#form-task-name").TextContent);

        page.Find("#change-task-name").Click();
        page.Find("#form-naming").Change("0");

        FormContentForm saved = Save(page);
        Assert.False(saved.IsNamedByPattern);
        Assert.Equal([("What is it?", FormAnswerPlace.Name, true), ("How many?", FormAnswerPlace.Unlinked, false)],
            saved.Questions.Select(question => (question.Label, question.Fills, question.IsRequired)));
    }

    [Theory]
    [InlineData("en", "This project is Private, so answers that fill a field are written here too")]
    [InlineData("ar", "هذا المشروع خاص، لذا تُكتب هنا أيضًا الإجابات التي تملأ حقلًا")]
    public void In_a_private_project_the_task_says_that_answers_are_written_down_too(string code, string told)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { Places = PLACES with { IsPrivate = true } });

        Assert.StartsWith(told, ShowBuilder().Find("#private-answers-written").TextContent);
    }

    [Theory]
    [InlineData("en", "Yes", "No", "Tag that “Yes” adds")]
    [InlineData("ar", "نعم", "لا", "الوسم الذي يضيفه «نعم»")]
    public void Yes_and_no_each_add_a_Tag_linked_to_a_Dropdown_or_not(string code, string yes, string no, string label)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-4").Click();
        Assert.Equal([yes, no], page.FindAll("#question-fixed-options li > span").Select(option => option.TextContent));
        Assert.Equal(label, WithoutIsolates(page.Find("label:has(#question-options-0-tag) .label").TextContent));

        page.Find("#question-options-0-tag").Change("1");
        Assert.Equal("New screen?", page.Find("#form-task-tags").TextContent.Trim());
        page.Find("#question-link").Change("1");
        page.Find("#question-options-0").Change("1");
        page.Find("#question-options-1").Change("2");

        Assert.Equal([(URGENT, 121L), (null, 122L)], Save(page).Questions[4].Options.Select(option => (option.TagId, option.FieldOptionId!.Value)));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void No_Tag_is_offered_where_the_project_lists_none_and_no_option_has_one()
    {
        Answer(BANNER_FORM with { Places = PLACES with { Tags = [new FormTag(RETIRED, "Old", IsListed: false)] } });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-question-3").Click();
        Assert.Empty(page.FindAll(".option-tag"));
        page.Find("#form-question-4").Click();
        Assert.Empty(page.FindAll(".option-tag, #question-fixed-options"));
    }

    [Theory]
    [InlineData("en", "Urgent (off the project's list)")]
    [InlineData("ar", "Urgent (ليس في قائمة المشروع)")]
    public async Task A_Tag_that_leaves_the_list_stays_on_the_options_not_saved_yet(string code, string old)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#ask-tags").Click();
        page.Find("#question-label").Change("What fits it?");
        page.Find("#form-question-3").Click();
        page.Find("#question-options-0-tag").Change("1");

        Answer(BANNER_FORM with { Places = PLACES with { Tags = PLACES.Tags.Select(tag => tag with { IsListed = false }).ToList() } });
        await RaiseAsync(page, LiveItemKind.ProjectTags);

        Assert.Equal(old, page.Find("#question-options-0-tag option[selected]").TextContent);
        Assert.Equal(code == "ar" ? "وسم مفقود" : "A tag is missing", page.Find("#form-tag-missing").TextContent);
        page.Find("#form-question-5").Click();
        Assert.Equal(old, page.Find("#question-options-0-tag option[selected]").TextContent);
        FormContentForm saved = Save(page);
        Assert.Equal([URGENT, null], saved.Questions[3].Options.Select(option => option.TagId));
        Assert.Equal(("What fits it?", URGENT), (saved.Questions[5].Label, Assert.Single(saved.Questions[5].Options).TagId));
    }

    [Theory]
    [InlineData("en", "A field is missing")]
    [InlineData("ar", "حقل مفقود")]
    public async Task Changes_not_saved_yet_outlast_a_change_of_the_projects_fields(string code, string missing)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-name").Change("Screen request");
        page.Find("#form-question-1").Click();
        page.Find("#question-label").Change("Brand, please");
        page.Find("#question-link").Change("1");
        page.Find("#form-question-3").Click();
        page.Find("#question-link").Change("1");
        page.Find("#question-options-0-tag").Change("1");

        CustomFieldSummary channel = CHANNEL_FIELD with { Options = [new CustomFieldOptionSummary(123, "Print"), new CustomFieldOptionSummary(121, "Website")] };
        Answer(BANNER_FORM with { Places = PLACES with { Fields = [channel, BRAND_FIELD with { IsListed = false }] } });
        await RaiseAsync(page, LiveItemKind.ProjectFields);

        Assert.Equal(["Print", "Website"], page.FindAll("#question-fixed-options li > span").Select(option => option.TextContent));
        Assert.Equal(missing, page.Find("#form-questions .field-missing").TextContent);
        FormContentForm saved = Save(page);
        Assert.Equal(("Screen request", "Brand, please", BRAND), (saved.Name, saved.Questions[1].Label, saved.Questions[1].CustomFieldId));
        Assert.Equal([("Print", 123L, null), ("Website", 121L, URGENT)], saved.Questions[3].Options.Select(option => (option.Name, option.FieldOptionId!.Value, option.TagId)));
    }

    [Theory]
    [InlineData(false, "What do you need?", "Which brand?")]
    [InlineData(true, "Which brand?", "What do you need?")]
    public void Going_back_from_a_pattern_takes_the_question_that_named_the_task_before_while_it_suits(bool isLinkedMeanwhile, string naming, string other)
    {
        Answer(BANNER_FORM with { Questions = [BANNER_FORM.Questions[1], BANNER_FORM.Questions[0]] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#change-task-name").Click();
        page.Find("#form-naming").Change("1");
        if (isLinkedMeanwhile)
        {
            page.Find("#form-question-1").Click();
            page.Find("#question-link").Change("1");
            page.Find("#question-required").Change(false);
            page.Find("#change-task-name").Click();
        }

        page.Find("#form-naming").Change("0");

        Assert.Contains(naming, page.Find("#form-named-by").TextContent);
        IReadOnlyList<FormQuestionForm> saved = Save(page).Questions;
        FormQuestionForm named = Assert.Single(saved, question => question.Fills == FormAnswerPlace.Name);
        Assert.Equal((naming, true), (named.Label, named.IsRequired));
        Assert.False(Assert.Single(saved, question => question.Label == other).IsRequired);
    }

    private static string WithoutIsolates(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private void Answer(FormBuilderView form) => Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), form);

    private IReadOnlyList<FormContentForm> Saved() => Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default));

    private FormContentForm Save(IRenderedComponent<FormBuilderPage> page)
    {
        page.Find("#form-builder").Submit();
        return Assert.Single(Saved());
    }

    /// <summary>Tells <paramref name="page" /> that <paramref name="kind" /> of its project changed.</summary>
    private Task RaiseAsync(IRenderedComponent<FormBuilderPage> page, LiveItemKind kind) =>
        page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(kind, DefaultServerAnswers.LAUNCH)));

    private IRenderedComponent<FormBuilderPage> ShowBuilder() =>
        Render<FormBuilderPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.FormId, BANNER));
}
