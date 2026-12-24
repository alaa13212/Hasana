using Bunit;
using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Making choice, yes or no and file questions, their limits, and questions that show only for some answers.</summary>
public sealed class FormChoiceMakingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;

    /// <summary>The channel, whether the app needs a new screen for App or Print, and its size, a heading in between, which depends on nothing.</summary>
    private static readonly FormBuilderView BANNER_FORM = new(BANNER, new FormProject(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true), "Banner request", string.Empty, string.Empty, IsOpen: false,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.SingleChoice, FormAnswerPlace.Description, "Which channel?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(21, "Web"), new FormOptionView(22, "App"), new FormOptionView(23, "Print")],
        },
        new FormQuestionView(3, FormQuestionKind.YesNo, FormAnswerPlace.Description, "New screen?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(31, string.Empty, true), new FormOptionView(32, string.Empty, false)],
            ShownFor = [22, 23],
        },
        new FormQuestionView(4, FormQuestionKind.Heading, FormAnswerPlace.Description, "Sizes", string.Empty, IsRequired: false),
        new FormQuestionView(5, FormQuestionKind.Number, FormAnswerPlace.Description, "How wide?", string.Empty, IsRequired: false) { ShownFor = [31] },
    ], "When do you need it?");

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDragging _dragging = new();

    public FormChoiceMakingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM);
        Server.Answer<IFormService, FormContentForm, IReadOnlyList<SavedFormQuestion>>(service => service.SaveFormAsync(default!, default), content => content.Questions
            .Select((question, place) => new SavedFormQuestion(question.Id ?? 100 + place, question.Options.Select((option, number) => (option.Key, Id: option.Id ?? 1000 + number)).ToDictionary(option => option.Key, option => option.Id)))
            .ToList());
    }

    [Theory]
    [InlineData("en", "Only when “Which channel?” is any of: App, Print", "Only when “New screen?” is Yes")]
    [InlineData("ar", "فقط إذا كانت إجابة «Which channel?» أيًّا من: App، Print", "فقط إذا كانت إجابة «New screen?» هي نعم")]
    public void A_dependent_question_stands_indented_and_says_for_which_answers_it_shows(string code, string any, string one)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        Assert.Equal(["--depth: 0", "--depth: 0", "--depth: 1", "--depth: 0", "--depth: 2"], Depths(page));
        Assert.Equal([any, one], page.FindAll("#form-questions .shown-for").Select(line => Flat(line.TextContent).Trim()));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Every_question_of_a_long_chain_stands_further_in_than_the_one_it_depends_on()
    {
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with
        {
            Questions = Enumerable.Range(0, 8).Select(place => new FormQuestionView(place + 1, FormQuestionKind.YesNo, FormAnswerPlace.Description, $"Question {place}", string.Empty, IsRequired: false)
            {
                Options = [new FormOptionView(10 * place + 1, string.Empty, true), new FormOptionView(10 * place + 2, string.Empty, false)],
                ShownFor = place == 0 ? [] : [10 * (place - 1) + 1],
            }).ToList(),
        });

        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        Assert.Equal(Enumerable.Range(0, 8).Select(depth => $"--depth: {depth}"), Depths(page));
        Assert.Equal("--deepest: 7", page.Find(".question-rows").GetAttribute("style"));
    }

    [Theory]
    [InlineData("en", "Option 1", "A choice needs at least one option, each with words of its own, up to 200 characters.")]
    [InlineData("ar", "الخيار 1", "يحتاج سؤال الاختيار إلى خيار واحد على الأقل، ولكل خيار نص غير مكرر في حدود 200 حرف.")]
    public void A_new_choice_starts_with_two_options_to_name_and_is_marked_until_they_are(string code, string first, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Add(page, FormQuestionKind.MultipleChoice);
        page.Find("#question-label").Change("Which colours?");
        Assert.Equal(first, page.Find("#question-options-0").GetAttribute("aria-label"));
        page.Find("#close-question").Click();
        _elements.Focused.Clear();

        page.Find("#form-builder").Submit();

        Assert.Equal(refused, page.Find("#question-options-refusal").TextContent);
        Assert.Equal(["question-options-0"], _elements.Focused);
        page.Find("#question-options-0").Change("Red");
        page.Find("#question-options-1").Change("Blue");
        page.Find("#question-options-add").Click();
        page.Find("#question-options-2").Change("Green");
        page.Find("#question-options-2-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        page.Find("#form-builder").Submit();
        page.Find("#form-builder").Submit();

        IReadOnlyList<FormContentForm> saved = Saved();
        Assert.Equal(["Red", "Green", "Blue"], saved[0].Questions[5].Options.Select(option => option.Name));
        Assert.Equal([1000L, 1001L, 1002L], saved[1].Questions[5].Options.Select(option => option.Id));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No number fits between these limits.")]
    [InlineData("ar", "لا يوجد رقم بين هذين الحدين.")]
    public void Numbers_and_texts_take_limits_and_impossible_ones_are_marked(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-0").Click();
        page.Find("#question-characters").Change("60");
        page.Find("#form-question-4").Click();
        page.Find("#question-min").Change("2.5");
        page.Find("#question-max").Change("2");
        page.Find("#question-whole").Change(true);
        Assert.Empty(page.FindAll("#question-characters"));

        page.Find("#form-builder").Submit();

        Assert.Equal(refused, page.Find("#question-max-refusal").TextContent);
        page.Find("#question-max").Change("40");
        page.Find("#form-builder").Submit();
        FormContentForm saved = Assert.Single(Saved());
        Assert.Equal((60, 2.5m, 40m, true), (saved.Questions[0].MaxCharacters, saved.Questions[4].MinNumber, saved.Questions[4].MaxNumber, saved.Questions[4].IsWholeNumber));
    }

    [Fact]
    public void A_limit_that_is_no_number_does_not_hold_up_saving_once_its_question_is_closed()
    {
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-4").Click();
        page.Find("#question-min").Change("wide");
        Assert.NotEmpty(page.FindAll("#question-min-refusal"));

        page.Find("#close-question").Click();
        page.Find("#form-builder").Submit();

        Assert.Null(Assert.Single(Saved()).Questions[4].MinNumber);
    }

    [Theory]
    [InlineData("en", "Always", "For some answers to: Which channel?", "Pick at least one answer.")]
    [InlineData("ar", "دائمًا", "لبعض إجابات: Which channel?", "اختر إجابة واحدة على الأقل.")]
    public void A_heading_is_made_to_show_for_some_answers_of_a_question_above_it(string code, string always, string channel, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-3").Click();
        Assert.Equal([always, channel], page.FindAll("#question-depends option").Select(option => option.TextContent).Take(2));

        page.Find("#question-depends").Change("1");

        Assert.Equal([true, false, false], page.FindAll("#question-shown-for input").Select(option => option.HasAttribute("checked")));
        page.Find("#question-shown-for-0").Change(false);
        Assert.Equal(refused, page.Find("#question-shown-for-refusal").TextContent);
        page.Find("#question-shown-for-1").Change(true);
        page.Find("#question-shown-for-2").Change(true);
        page.Find("#form-builder").Submit();
        FormContentForm saved = Assert.Single(Saved());
        Assert.Equal(saved.Questions[1].Options.Skip(1).Select(option => option.Key), saved.Questions[3].ShownFor);
    }

    [Theory]
    [InlineData("en", "To show it only for some answers, put a choice or yes or no question above it.")]
    [InlineData("ar", "ليظهر لبعض الإجابات فقط، ضع فوقه سؤال اختيار أو سؤال نعم أو لا.")]
    public void The_question_that_names_the_task_always_shows_and_one_with_no_choice_above_says_what_it_needs(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-question-0").Click();
        Assert.Empty(page.FindAll("#question-depends, #question-always-shown"));

        page.Find("#form-question-1").Click();
        Assert.Equal(told, page.Find("#question-always-shown").TextContent);
    }

    [Theory]
    [InlineData("en", "A question that depends on an answer stays below the question it depends on.")]
    [InlineData("ar", "السؤال الذي يعتمد على إجابة يبقى أسفل السؤال الذي يعتمد عليه.")]
    public async Task No_way_of_moving_puts_a_question_above_the_one_it_depends_on(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-2").Click();
        Assert.True(page.Find("#question-up").HasAttribute("disabled"));
        Assert.Equal(told, page.Find("#question-stays-below").TextContent);

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(4, null, 2)));
        Assert.Equal(told, page.Find("#question-move-blocked").TextContent);
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(1, null, 5)));
        Assert.Equal(told, page.Find("#question-move-blocked").TextContent);
        page.Find("#form-question-2-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        Assert.Equal([1, 2, 3, 4, 5], Order());

        page.Find("#question-down").Click();
        Assert.Equal([1, 2, 4, 3, 5], Order());
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(1, null, 1)));
        Assert.Empty(page.FindAll("#question-move-blocked"));
        page.Find("#form-question-2-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        Assert.Equal([2, 4, 1, 3, 5], Order());
        Assert.Equal("form-question-1-handle", _elements.Focused[^1]);

        IEnumerable<long> Order()
        {
            page.Find("#form-builder").Submit();
            return Saved()[^1].Questions.Select(question => question.Id!.Value);
        }
    }

    [Theory]
    [InlineData("en", "These depend on its answer and will always show: New screen?")]
    [InlineData("ar", "تعتمد هذه على إجابته وستظهر دائمًا: New screen?")]
    public void Removing_a_question_others_depend_on_names_them_and_asks_first(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();

        Assert.Equal(told, Flat(page.Find("#question-remove-dialog p").TextContent).Trim());
        Assert.Equal("question-remove-dialog", page.Find("#question-remove").GetAttribute("commandfor"));
        Assert.Null(page.Find("#question-remove-dialog").Closest("form"));
        Assert.Equal(5, page.FindAll("#form-questions > li").Count);
        page.Find("#question-remove-confirm").Click();

        page.Find("#form-builder").Submit();
        FormContentForm saved = Assert.Single(Saved());
        Assert.Equal([1L, 3L, 4L, 5L], saved.Questions.Select(question => question.Id!.Value));
        Assert.Equal([false, false, false, true], saved.Questions.Select(question => question.IsDependent));
    }

    [Theory]
    [InlineData("en", "These no longer show for the option that is gone: New screen?", "These now always show, because every option they depended on is gone: New screen?")]
    [InlineData("ar", "لم تعد هذه تظهر للخيار الذي أُزيل: New screen?", "تظهر هذه الآن دائمًا، لأن كل الخيارات التي اعتمدت عليها أُزيلت: New screen?")]
    public void Taking_out_options_says_which_questions_lose_them(string code, string narrowed, string gone)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();
        page.Find("#question-options-0-remove").Click();
        Assert.Empty(page.FindAll("#conditions-narrowed, #conditions-gone"));

        page.Find("#question-options-0-remove").Click();
        Assert.Equal(narrowed, Flat(page.Find("#conditions-narrowed").TextContent).Trim());
        page.Find("#question-options-0-remove").Click();

        Assert.Equal(gone, Flat(page.Find("#conditions-gone").TextContent).Trim());
        Assert.Empty(page.FindAll("#conditions-narrowed"));
        page.Find("#form-question-0").Click();
        Assert.Empty(page.FindAll("#conditions-gone"));
    }

    [Fact]
    public void Every_lost_condition_stays_listed_through_later_changes_until_the_question_is_closed()
    {
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with
        {
            Questions =
            [
                BANNER_FORM.Questions[0],
                BANNER_FORM.Questions[1],
                BANNER_FORM.Questions[2] with { ShownFor = [21] },
                BANNER_FORM.Questions[3] with { ShownFor = [22, 23] },
            ],
        });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();

        page.Find("#question-options-0-remove").Click();
        page.Find("#question-options-0").Change("Mobile");
        Assert.EndsWith(": New screen?", Told("#conditions-gone"));
        page.Find("#question-options-0-remove").Click();
        Assert.EndsWith(": New screen?", Told("#conditions-gone"));
        Assert.EndsWith(": Sizes", Told("#conditions-narrowed"));
        page.Find("#question-options-0-remove").Click();

        Assert.EndsWith(": New screen?, Sizes", Told("#conditions-gone").Replace(" and ", ", "));
        Assert.Empty(page.FindAll("#conditions-narrowed"));
        page.Find("#close-question").Click();
        page.Find("#form-question-1").Click();
        Assert.Empty(page.FindAll("#conditions-gone, #conditions-narrowed"));

        string Told(string selector) => Flat(page.Find(selector).TextContent).Trim();
    }

    [Fact]
    public void Turning_a_choice_into_another_kind_keeps_its_options_or_says_who_loses_them()
    {
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();

        Turn(FormQuestionKind.MultipleChoice);
        Assert.Equal("Web", page.Find("#question-options-0").GetAttribute("value"));
        Assert.Empty(page.FindAll("#conditions-gone"));
        Turn(FormQuestionKind.YesNo);

        Assert.NotEmpty(page.FindAll("#conditions-gone"));
        Assert.Empty(page.FindAll("#question-options"));

        void Turn(FormQuestionKind kind) => page.Find("#question-kind").Change(((int)kind).ToString());
    }

    [Theory]
    [InlineData("en", "Attachments")]
    [InlineData("ar", "المرفقات")]
    public void A_question_for_files_fills_the_attachments_of_the_task(string code, string attachments)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Empty(page.FindAll("#form-task-attachments"));

        Add(page, FormQuestionKind.Files);
        page.Find("#question-label").Change("Any pictures?");

        Assert.Equal(attachments, page.Find("#question-fills").TextContent);
        Assert.Equal("Any pictures?", page.Find("#form-task-attachments").TextContent.Trim());
        page.Find("#form-builder").Submit();
        Assert.Equal((FormQuestionKind.Files, FormAnswerPlace.Attachments), (Saved()[0].Questions[5].Kind, Saved()[0].Questions[5].Fills));
    }

    private static IEnumerable<string?> Depths(IRenderedComponent<FormBuilderPage> page) => page.FindAll("#form-questions > li").Select(row => row.GetAttribute("style"));

    private static void Add(IRenderedComponent<FormBuilderPage> page, FormQuestionKind kind)
    {
        page.Find("#add-question").Click();
        page.Find($"#add-question-{kind}").Click();
    }

    private IReadOnlyList<FormContentForm> Saved() => Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default));

    private IRenderedComponent<FormBuilderPage> ShowBuilder() =>
        Render<FormBuilderPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.FormId, BANNER));
}
