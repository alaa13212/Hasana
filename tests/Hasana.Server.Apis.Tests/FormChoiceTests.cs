using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Choice and yes or no questions of a Form, the limits an editor sets, and questions that show only for some answers.</summary>
public sealed class FormChoiceTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task Picked_options_are_written_in_the_order_they_are_offered_and_yes_or_no_in_the_language_of_its_question()
    {
        long form = await Forms.OpenAsync(content => content.Questions.AddRange(
        [
            FormCast.Choice((FormQuestionKind.SingleChoice, "Which size?"), "Small", "*Large*"),
            FormCast.Choice((FormQuestionKind.MultipleChoice, "Which channels?"), "Web", "App", "Print"),
            FormCast.Question(FormQuestionKind.YesNo, "Is it urgent?"),
            FormCast.Question(FormQuestionKind.YesNo, "هل راجعه فريق Brand؟"),
            FormCast.Question(FormQuestionKind.YesNo, "هل هو سري؟"),
        ]));

        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling =>
        {
            FormCast.Pick(filling.Answers[2], 1);
            FormCast.Pick(filling.Answers[3], 2, 0);
            FormCast.Pick(filling.Answers[4], 1);
            FormCast.Pick(filling.Answers[5], 0);
            FormCast.Pick(filling.Answers[6], 1);
        });

        Assert.Equal(
            """
            **Which size?**

            \*Large\*

            **Which channels?**

            - Web
            - Print

            **Is it urgent?**

            No

            **هل راجعه فريق Brand؟**

            نعم

            **هل هو سري؟**

            لا
            """.ReplaceLineEndings("\n"), (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Description);
    }

    [Fact]
    public async Task An_option_the_question_does_not_have_two_for_one_and_an_answer_of_another_kind_are_refused()
    {
        long form = await Forms.OpenAsync(content => content.Questions.AddRange(
        [
            FormCast.Choice((FormQuestionKind.SingleChoice, "Which size?"), "Small", "Large"),
            FormCast.Choice((FormQuestionKind.MultipleChoice, "Which channels?"), "Web", "App"),
            FormCast.Question(FormQuestionKind.YesNo, "Urgent?"),
            FormCast.Question(FormQuestionKind.ShortText, "Anything else?"),
        ]));
        IReadOnlyList<FormQuestionView> questions = (await Forms.ReadAsync(Cast.Omar, form)).Questions;
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"));
        sent.Answers.AddRange(
        [
            new SubmittedAnswer { QuestionId = questions[2].Id, OptionIds = questions[2].Options.Select(option => option.Id).ToList() },
            new SubmittedAnswer { QuestionId = questions[3].Id, OptionIds = [questions[2].Options[0].Id] },
            new SubmittedAnswer { QuestionId = questions[4].Id, Text = "Yes" },
            new SubmittedAnswer { QuestionId = questions[5].Id, OptionIds = [questions[4].Options[0].Id] },
        ]);

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => Forms.Of(Cast.Omar).SendAsync(sent, Ct));

        Assert.Equal(questions.Skip(2).Select(question => (question.Id, Refusal.UnreadableAnswer)), refused.Answers.Select(answer => (answer.QuestionId, answer.Reason)));
    }

    [Fact]
    public async Task Numbers_and_texts_are_held_to_the_limits_the_editor_set()
    {
        long form = await Forms.OpenAsync(content =>
        {
            content.Questions[0].MaxCharacters = 10;
            content.Questions.AddRange(
            [
                Limited(FormCast.Question(FormQuestionKind.LongText, "Why?"), question => question.MaxCharacters = 5),
                Limited(FormCast.Question(FormQuestionKind.Number, "How wide?"), question => (question.MinNumber, question.MaxNumber) = (0.5m, 100)),
                Limited(FormCast.Question(FormQuestionKind.Number, "How tall?"), question => question.MaxNumber = 100),
                Limited(FormCast.Question(FormQuestionKind.Number, "How many?"), question => question.IsWholeNumber = true),
            ]);
        });

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => Forms.SendAsync((Cast.Omar, form, "A banner so"), filling =>
        {
            filling.Answers[2].Text = "**123456**";
            filling.Answers[3].Number = 0.4m;
            filling.Answers[4].Number = 100.01m;
            filling.Answers[5].Number = 2.5m;
        }));
        await Forms.SendAsync((Cast.Omar, form, "Ten chars."), filling =>
        {
            filling.Answers[2].Text = "[**12345**](https://example.com/brief)";
            filling.Answers[3].Number = 0.5m;
            filling.Answers[4].Number = 100;
            filling.Answers[5].Number = -2.0m;
        });

        Assert.Equal([Refusal.AnswerTooLong, Refusal.AnswerTooLong, Refusal.AnswerOutOfRange, Refusal.AnswerOutOfRange, Refusal.AnswerNotWhole], refused.Answers.Select(answer => answer.Reason));

        static FormQuestionForm Limited(FormQuestionForm question, Action<FormQuestionForm> limit)
        {
            limit(question);
            return question;
        }
    }

    [Fact]
    public async Task Limits_and_options_that_leave_no_answer_or_do_not_suit_the_kind_are_refused()
    {
        long id = await Forms.OpenAsync();

        await RefusedAsync(Refusal.InvalidNumberLimits, Number(question => (question.MinNumber, question.MaxNumber) = (3, 2)));
        await RefusedAsync(Refusal.InvalidNumberLimits, Number(question => (question.MinNumber, question.MaxNumber, question.IsWholeNumber) = (2.1m, 2.9m, true)));
        await RefusedAsync(Refusal.InvalidCharacterLimit, Number(question => question.MaxCharacters = 5));
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[0].MinNumber = 1);
        await RefusedAsync(Refusal.InvalidCharacterLimit, content => content.Questions[0].MaxCharacters = 0);
        await RefusedAsync(Refusal.InvalidCharacterLimit, content => content.Questions[0].MaxCharacters = QuestionAnswer.MAX_LINE_LENGTH + 1);
        await RefusedAsync(Refusal.InvalidFormOptions, Choice());
        await RefusedAsync(Refusal.InvalidFormOptions, Choice("Web", " "));
        await RefusedAsync(Refusal.InvalidFormOptions, Choice("Web", "web"));
        await RefusedAsync(Refusal.TooManyFormOptions, Choice(Names(101)));
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[0].Options = [FormOptionForm.New() with { Name = "Web" }]);
        await RefusedAsync(Refusal.InvalidFormQuestions, content =>
        {
            FormQuestionForm question = FormCast.Question(FormQuestionKind.YesNo, "Urgent?");
            question.Options = question.Options.Take(1).ToList();
            content.Questions.Add(question);
        });
        await RefusedAsync(Refusal.InvalidFormQuestions, content =>
        {
            FormQuestionForm question = FormCast.Choice((FormQuestionKind.SingleChoice, "Which?"), "Web", "App");
            content.Questions.AddRange([question, FormCast.Choice((FormQuestionKind.SingleChoice, "And?"), "Web")]);
            content.Questions[^1].Options = question.Options;
        });
        await RefusedAsync(Refusal.InvalidFormQuestions, content =>
        {
            content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Pictures?"));
            content.Questions[^1].Fills = FormAnswerPlace.Unlinked;
        });

        await Forms.ChangeAsync(id, Choice(Names(100)));

        Task RefusedAsync(Refusal expected, Action<FormContentForm> change) => TestWorkspace.AssertRefusedAsync(expected, () => Forms.ChangeAsync(id, change));

        static string[] Names(int count) => Enumerable.Range(1, count).Select(number => $"Option {number}").ToArray();

        static Action<FormContentForm> Choice(params string[] options) => content => content.Questions.Add(FormCast.Choice((FormQuestionKind.SingleChoice, "Which?"), options));

        static Action<FormContentForm> Number(Action<FormQuestionForm> limit) => content =>
        {
            content.Questions.Add(FormCast.Question(FormQuestionKind.Number, "How wide?"));
            limit(content.Questions[^1]);
        };
    }

    [Fact]
    public async Task A_question_shows_for_any_of_its_options_down_a_chain_and_a_hidden_one_is_neither_required_nor_kept()
    {
        long form = await Forms.OpenAsync(Chain);

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingAnswer, () => Forms.SendAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[2], 1)));
        long shown = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling =>
        {
            FormCast.Pick(filling.Answers[2], 2);
            FormCast.Pick(filling.Answers[3], 0);
            filling.Answers[4].Line = "Aisha";
        });
        long hidden = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling =>
        {
            FormCast.Pick(filling.Answers[2], 1);
            FormCast.Pick(filling.Answers[3], 0);
            filling.Answers[4].Line = "Aisha";
            FormCast.Pick(filling.Answers[2], 0);
        });

        Assert.Contains("Aisha", await DescriptionAsync(shown));
        Assert.Equal("**Which channel?**\n\nWeb", await DescriptionAsync(hidden));
    }

    [Fact]
    public async Task An_answer_to_a_hidden_question_sent_through_the_API_is_dropped_whatever_it_holds()
    {
        long form = await Forms.OpenAsync(Chain);
        IReadOnlyList<FormQuestionView> questions = (await Forms.ReadAsync(Cast.Omar, form)).Questions;
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[2], 0));
        sent.Answers.AddRange(
        [
            new SubmittedAnswer { QuestionId = questions[3].Id, OptionIds = [questions[3].Options[0].Id] },
            new SubmittedAnswer { QuestionId = questions[4].Id, Number = 4 },
        ]);

        long task = (await Forms.Of(Cast.Omar).SendAsync(sent, Ct)).TaskId;

        Assert.Equal("**Which channel?**\n\nWeb", await DescriptionAsync(task));
    }

    [Fact]
    public async Task A_question_depends_only_on_options_of_one_question_asked_before_it()
    {
        long id = await Forms.OpenAsync();

        await RefusedAsync(Refusal.InvalidCondition, content => Chain(content, questions => questions.Reverse()));
        await RefusedAsync(Refusal.InvalidCondition, content =>
        {
            Chain(content);
            content.Questions[4].ShownFor = [content.Questions[2].Options[0].Key, content.Questions[3].Options[0].Key];
        });
        await RefusedAsync(Refusal.InvalidCondition, content =>
        {
            Chain(content);
            content.Questions[4].ShownFor = [Guid.NewGuid()];
        });
        await RefusedAsync(Refusal.MissingCondition, content =>
        {
            Chain(content);
            content.Questions[4].ShownFor = [];
        });
        await RefusedAsync(Refusal.InvalidFormQuestions, content =>
        {
            Chain(content);
            content.Questions.Insert(5, content.Questions[0]);
            content.Questions.RemoveAt(0);
            FormCast.ShownFor(content.Questions[4], (content.Questions[1], [0]));
        });

        Task RefusedAsync(Refusal expected, Action<FormContentForm> change) => TestWorkspace.AssertRefusedAsync(expected, () => Forms.ChangeAsync(id, change));
    }

    [Fact]
    public async Task Saving_keeps_the_options_and_conditions_and_answers_the_ids_of_new_ones()
    {
        long id = await Forms.OpenAsync(Chain);
        FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        long web = content.Questions[2].Options[0].Id!.Value;
        content.Questions[2].Options = [content.Questions[2].Options[2] with { Name = "Paper" }, FormOptionForm.New() with { Name = "Radio" }, content.Questions[2].Options[0]];
        content.DropLostConditions();

        IReadOnlyList<SavedFormQuestion> saved = (await Forms.Of(Cast.Dina).SaveFormAsync(content, Ct)).Questions;

        IReadOnlyList<FormQuestionView> questions = (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Questions;
        Assert.Equal(["Paper", "Radio", "Web"], questions[2].Options.Select(option => option.Name));
        Assert.Equal(web, questions[2].Options[2].Id);
        Assert.Equal(questions[2].Options.Select(option => option.Id), content.Questions[2].Options.Select(option => saved[2].OptionIds[option.Key]));
        Assert.Equal([questions[2].Options[0].Id], questions[3].ShownFor);
        Assert.Equal([questions[3].Options[0].Id], questions[4].ShownFor);
    }

    [Fact]
    public async Task Saving_a_form_with_options_and_conditions_unchanged_records_no_change()
    {
        long id = await Forms.OpenAsync(Chain);

        await Forms.ChangeAsync(id, _ => { });
        Assert.Single(await ChangesAsync());
        await Forms.ChangeAsync(id, content => content.Questions[3].ShownFor = content.Questions[3].ShownFor.Take(1).ToList());

        Assert.Equal(2, (await ChangesAsync()).Count);

        async Task<IReadOnlyList<ProjectActivityView>> ChangesAsync() =>
            (await Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser).GetActivityAsync(Cast.ProjectId, Ct)).Where(entry => entry.Kind == ProjectActivityKind.FormChanged).ToList();
    }

    /// <summary>Adds a choice of channel, a yes or no question that shows for App or Print, and a required name that shows for its yes.</summary>
    private static void Chain(FormContentForm content) => Chain(content, questions => questions);

    private static void Chain(FormContentForm content, Func<IEnumerable<FormQuestionForm>, IEnumerable<FormQuestionForm>> order)
    {
        FormQuestionForm channel = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web", "App", "Print");
        FormQuestionForm isReviewed = FormCast.ShownFor(FormCast.RequiredQuestion(FormQuestionKind.YesNo, "Reviewed?"), (channel, [1, 2]));
        FormQuestionForm reviewer = FormCast.ShownFor(FormCast.RequiredQuestion(FormQuestionKind.ShortText, "By whom?"), (isReviewed, [0]));
        content.Questions.AddRange(order([channel, isReviewed, reviewer]));
    }

    private async Task<string> DescriptionAsync(long task) => (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Description;
}
