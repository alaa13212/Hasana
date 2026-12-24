using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Hasana.Domain.WizardRounds;

namespace Hasana.Domain.Tests;

/// <summary>Which JSON files are Wizard rounds or answers to one, and why others that look like one are not.</summary>
public sealed class WizardFileReaderTests
{
    private const string CHOICE = """{ "id": "a", "section": "Look", "title": "Hero", "options": ["Blue", "Red"] }""";

    [Fact]
    public void A_round_is_read_with_every_part_of_its_questions()
    {
        WizardRound round = WizardFileReader.Read(Round("""
            { "id": "a", "section": "Look", "title": "Hero", "question": "Which?", "context": "Two were drawn.", "recommend": "Blue", "because": "It is calm.",
              "customLabel": "Another colour", "skip": false, "links": [{ "label": "Drawings", "url": "https://art.example/1" }, { "label": "Trick", "url": "javascript:alert(1)" }],
              "options": [{ "label": "Blue", "text": "Like the sea" }, { "label": "Red" }],
              "followups": [{ "id": "a1", "when": ["Blue"], "title": "Shade", "options": ["Light", "Dark"], "custom": false }] },
            { "id": "b", "section": "Look", "title": "Size", "type": "number", "min": 0.5, "max": 4, "step": 0.5, "unit": "m", "recommend": 2 },
            { "id": "c", "section": "Sound", "title": "Themes", "type": "batch", "options": ["Keep", "Drop"], "items": [{ "id": "x", "label": "Intro", "note": "Short", "recommend": "Keep" }] }
            """)).Round!;

        Assert.Equal("Checkout", round.Title);
        WizardQuestion choice = round.Questions[0];
        Assert.Equal(("Which?", "Two were drawn.", "Blue", "It is calm.", "Another colour"), (choice.Question, choice.Context, choice.Recommended, choice.Because, choice.TypedLabel));
        Assert.Equal((true, false), (choice.IsTypingAllowed, choice.IsSkippable));
        Assert.Equal([new WizardOption("Blue", "Like the sea"), new WizardOption("Red", null)], choice.Options);
        Assert.Equal([new WizardLink("Drawings", "https://art.example/1"), new WizardLink("Trick", null)], choice.Links);
        WizardQuestion followUp = Assert.Single(choice.FollowUps);
        Assert.Equal(("a1", "Look", false), (followUp.Id, followUp.Section, followUp.IsTypingAllowed));
        Assert.Equal(["Blue"], followUp.When);
        Assert.Equal((new WizardRange(0.5m, 4, 0.5m, "m"), 2m), (round.Questions[1].Range, round.Questions[1].RecommendedNumber));
        Assert.Equal(new WizardLine("x", "Intro") { Note = "Short", Recommended = "Keep" }, Assert.Single(round.Questions[2].Lines));
    }

    [Theory]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A", "B"] }""", WizardProblemKind.Ranking)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "bracket", "options": ["A", "B", "C", "D"] }""", WizardProblemKind.Bracket)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "slider", "options": ["A"] }""", WizardProblemKind.UnknownType)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "quote", "text": "Q" }] }""", WizardProblemKind.Evidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "extra": { "label": "More", "blocks": [] } }""", WizardProblemKind.Popup)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "followups": [{ "id": "f", "title": "F", "options": ["A"], "extra": [{ "label": "More" }] }] }""", WizardProblemKind.Popup)]
    [InlineData("""{ "id": "b", "section": "S", "options": ["A"] }""", WizardProblemKind.MissingWords)]
    [InlineData("""{ "id": " ", "section": "S", "title": "T", "options": ["A"] }""", WizardProblemKind.MissingWords)]
    [InlineData("""{ "id": "a", "section": "S", "title": "T", "options": ["A"] }""", WizardProblemKind.RepeatedId)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "followups": [{ "id": "a", "title": "F", "options": ["A"] }] }""", WizardProblemKind.RepeatedId)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T" }""", WizardProblemKind.MissingOptions)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": [], "custom": false }""", WizardProblemKind.MissingOptions)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A", "A"] }""", WizardProblemKind.RepeatedOption)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": [{ "label": "A" }, { "label": "B" }, { "label": "C" }, { "label": "D" }] }""", WizardProblemKind.TooManyCards)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 5, "max": 1 }""", WizardProblemKind.WrongRange)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 1, "max": 5, "step": 0 }""", WizardProblemKind.WrongRange)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "max": 5 }""", WizardProblemKind.WrongRange)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "batch", "options": ["A"], "items": [] }""", WizardProblemKind.WrongRows)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "batch", "options": [{ "label": "A" }], "items": [{ "id": "x", "label": "X" }] }""", WizardProblemKind.WrongRows)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "batch", "options": ["A"], "items": [{ "id": "x", "label": "X" }, { "id": "x", "label": "Y" }] }""", WizardProblemKind.RepeatedId)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 1, "max": 5, "followups": [{ "id": "f", "title": "F", "options": ["A"] }] }""", WizardProblemKind.WrongFollowUp)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "followups": [{ "id": "f", "title": "F", "options": ["A"], "when": ["Z"] }] }""", WizardProblemKind.WrongFollowUp)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "followups": [{ "id": "f", "title": "F", "options": ["A"], "followups": [{ "id": "g", "title": "G", "options": ["A"] }] }] }""", WizardProblemKind.WrongFollowUp)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "recommend": "Z" }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "recommend": "" }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "followups": [{ "id": "f", "title": "F", "options": ["B"], "recommend": "A" }] }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 1, "max": 5, "recommend": 6 }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 1, "max": 5, "recommend": "3" }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "batch", "options": ["A"], "items": [{ "id": "x", "label": "X", "recommend": "Z" }] }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "batch", "options": ["A"], "recommend": "A", "items": [{ "id": "x", "label": "X" }] }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "context": 5 }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["\ud800"] }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T\u0000", "options": ["A"] }""", WizardProblemKind.WrongPart)]
    [InlineData("5", WizardProblemKind.WrongPart)]
    public void A_wrong_question_is_never_half_shown_and_is_named_by_its_place(string question, WizardProblemKind problem)
    {
        WizardFile file = WizardFileReader.Read(Round($"{CHOICE}, {question}"));

        Assert.Null(file.Round);
        Assert.Equal(new WizardProblem(problem, 2), file.Problem);
    }

    [Theory]
    [InlineData("""{ "config": { "title": "T" }, "questions": [] }""", WizardProblemKind.NoQuestions)]
    [InlineData("""{ "config": { "tagline": "T" }, "questions": [{}] }""", WizardProblemKind.MissingTitle)]
    [InlineData("""{ "questions": [{ "id": "a", "section": "S", "title": "T", "options": ["A"] }] }""", WizardProblemKind.MissingTitle)]
    [InlineData("""{ "config": { "title": "T", "needs_wizard": "soon" }, "questions": [{}] }""", WizardProblemKind.WrongVersion)]
    [InlineData("""{ "config": { "title": "T", "kind": "brainstorm" }, "topic": "X" }""", WizardProblemKind.Brainstorm)]
    [InlineData("""{ "meta": { "kind": "brainstorm" } }""", WizardProblemKind.Brainstorm)]
    [InlineData("""{ "meta": { "kind": "backup" }, "rounds": [] }""", WizardProblemKind.Backup)]
    [InlineData("""[{ "id": "a", "section": "S", "title": "T", "options": ["A"] }]""", WizardProblemKind.BareList)]
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "issue": "T", "status": "ranked", "answer": ["A", "B"] }] }""", WizardProblemKind.Ranking)]
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "issue": "T", "status": "picked", "answer": "A", "matches": [] }] }""", WizardProblemKind.Bracket)]
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "status": "picked" }] }""", WizardProblemKind.WrongPart)]
    public void A_file_that_looks_like_a_round_says_why_it_is_not_one(string text, WizardProblemKind problem) =>
        Assert.Equal(problem, WizardFileReader.Read(text).Problem?.Kind);

    [Theory]
    [InlineData("{")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("""[{ "id": 1 }]""")]
    [InlineData("""{ "questions": "many" }""")]
    [InlineData("""{ "questions": [{ "text": "How many?", "options": ["1", "2"] }] }""")]
    [InlineData("""{ "meta": { "tool": "other" }, "answers": [] }""")]
    public void Any_other_file_is_plain_code_without_a_reason(string text) => Assert.Equal(WizardFile.NONE, WizardFileReader.Read(text));

    [Theory]
    [InlineData(4.3, 4.5)]
    [InlineData(4.1, 4)]
    [InlineData(5.9, 5.5)]
    [InlineData(0, 0)]
    public void A_recommended_number_between_two_steps_is_the_nearest_one_the_question_takes(double recommended, double read)
    {
        string number = recommended.ToString(CultureInfo.InvariantCulture);
        WizardQuestion question = WizardFileReader.Read(Round($$"""{ "id": "b", "section": "S", "title": "T", "type": "number", "min": 0, "max": 5.9, "step": 0.5, "recommend": {{number}} }""")).Round!.Questions[0];

        Assert.Equal((decimal)read, question.RecommendedNumber);
        Assert.True(question.Range!.Takes(question.RecommendedNumber!.Value));
    }

    [Fact]
    public void A_file_of_the_largest_size_with_many_options_and_follow_ups_is_read_once_through()
    {
        string options = string.Join(',', Enumerable.Range(0, 40_000).Select(index => $"\"{index}\""));
        string followUps = string.Join(',', Enumerable.Range(0, 12_000).Select(index => $$"""{"id":"f{{index}}","title":"F","when":["{{index}}"],"options":["A"]}"""));
        string text = Round($$"""{ "id": "a", "section": "S", "title": "T", "options": [{{options}}], "followups": [{{followUps}}] }""");
        Assert.InRange(text.Length, WizardRound.MAX_BYTES * 8 / 10, WizardRound.MAX_BYTES);

        Stopwatch taken = Stopwatch.StartNew();
        WizardQuestion question = Assert.Single(WizardFileReader.Read(text).Round!.Questions);

        Assert.InRange(taken.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Equal((40_000, 12_000), (question.Options.Count, question.FollowUps.Count));
    }

    [Fact]
    public void The_answers_to_a_round_nested_as_deep_as_a_round_may_be_read_back()
    {
        const int AROUND = 3;
        const int MAX_DEPTH = 64;
        string source = Nested(MAX_DEPTH - AROUND);
        WizardFinish finish = new(WizardFileReader.Read(source).Round!, new WizardReplies([]), source) { PersonId = 42, PersonName = "Mona", At = DateTimeOffset.UnixEpoch };

        Assert.Equal(1, WizardFileReader.Read(WizardAnswersWriter.Write(finish)).Answers!.Total);
        Assert.Null(WizardFileReader.Read(Nested(MAX_DEPTH - AROUND + 1)).Round);

        static string Nested(int depth) => Round($$"""{ "id": "a", "section": "S", "title": "T", "options": ["A"], "unheard": {{new string('[', depth)}}{{new string(']', depth)}} }""");
    }

    [Fact]
    public void Answers_count_each_question_once_and_only_when_whole()
    {
        WizardRound round = WizardFileReader.Read(Round("""
            { "id": "a", "section": "S", "title": "A", "options": ["Blue", "Red"], "followups": [{ "id": "a1", "when": ["Blue"], "title": "F", "options": ["X"] }, { "id": "a2", "title": "G", "options": ["Y"] }] },
            { "id": "c", "section": "S", "title": "C", "type": "batch", "options": ["Keep"], "items": [{ "id": "x", "label": "X" }, { "id": "y", "label": "Y" }] },
            { "id": "d", "section": "S", "title": "D", "options": ["Yes"] }
            """)).Round!;

        Assert.Equal(0, Count(new WizardReply("a") { Choice = "Blue" }, new WizardReply("a2") { Choice = "Y" }));
        Assert.Equal(1, Count(new WizardReply("a") { Choice = "Red" }, new WizardReply("a2") { Choice = "Y" }));
        Assert.Equal(1, Count(new WizardReply("a") { Typed = "Green" }, new WizardReply("a2") { Choice = "Y" }));
        Assert.Equal(0, Count(new WizardReply("c", "x") { Choice = "Keep" }));
        Assert.Equal(1, Count(new WizardReply("c", "x") { Choice = "Keep" }, new WizardReply("c", "y") { Choice = "Keep" }));
        Assert.Equal(0, Count(new WizardReply("d") { Note = "Later" }));

        int Count(params WizardReply[] replies) => new WizardReplies(replies).CountIn(round);
    }

    [Theory]
    [InlineData("a", null, "Blue", null, null, true)]
    [InlineData("a", null, "Green", null, null, false)]
    [InlineData("a", null, null, "Green", null, true)]
    [InlineData("a", null, "Blue", "Green", null, false)]
    [InlineData("a", "x", "Blue", null, null, false)]
    [InlineData("a1", null, "Light", null, null, true)]
    [InlineData("a1", null, null, "Mauve", null, false)]
    [InlineData("b", null, null, null, 1.5, true)]
    [InlineData("b", null, null, null, 1.2, false)]
    [InlineData("b", null, null, null, 9.0, false)]
    [InlineData("c", "x", "Keep", null, null, true)]
    [InlineData("c", "x", null, "Maybe", null, false)]
    [InlineData("c", "z", "Keep", null, null, false)]
    [InlineData("c", null, "Keep", null, null, false)]
    [InlineData("c", null, null, null, null, true)]
    [InlineData("z", null, "Blue", null, null, false)]
    public void Only_an_answer_its_question_offers_is_taken(string question, string? line, string? choice, string? typed, double? number, bool isTaken)
    {
        WizardRound round = WizardFileReader.Read(Round("""
            { "id": "a", "section": "S", "title": "A", "options": ["Blue", "Red"], "followups": [{ "id": "a1", "title": "F", "options": ["Light"], "custom": false }] },
            { "id": "b", "section": "S", "title": "B", "type": "number", "min": 0.5, "max": 4, "step": 0.5 },
            { "id": "c", "section": "S", "title": "C", "type": "batch", "options": ["Keep"], "items": [{ "id": "x", "label": "X" }] }
            """)).Round!;

        Assert.Equal(isTaken, round.Takes(new WizardReply(question, line) { Choice = choice, Typed = typed, Number = (decimal?)number }));
    }

    [Fact]
    public void The_answers_file_holds_every_question_in_the_wizards_own_shape_and_reads_back()
    {
        string source = Round("""
            { "id": "a", "section": "S", "title": "لون", "question": "Which?", "options": ["Blue", "Red"], "followups": [{ "id": "a1", "when": ["Blue"], "title": "F", "question": "Shade?", "options": ["Light"] }, { "id": "a2", "when": ["Red"], "title": "G", "options": ["Y"] }] },
            { "id": "b", "section": "S", "title": "B", "type": "number", "min": 1, "max": 9, "unit": "GB" },
            { "id": "c", "section": "S", "title": "C", "type": "batch", "options": ["Keep"], "items": [{ "id": "x", "label": "X" }, { "id": "y", "label": "Y" }] },
            { "id": "d", "section": "S", "title": "D", "options": ["Yes"], "unheard": 1.50 }
            """);
        WizardReplies replies = new([
            new WizardReply("a") { Choice = "Blue", Note = "Calm" }, new WizardReply("a1") { Typed = "Pale" }, new WizardReply("a2") { Choice = "Y" },
            new WizardReply("b") { Number = 4 }, new WizardReply("c", "x") { Choice = "Keep", Note = "Short" },
        ]);

        string written = WizardAnswersWriter.Write(new WizardFinish(WizardFileReader.Read(source).Round!, replies, source)
        {
            PersonId = 42,
            PersonName = "Mona",
            At = new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero),
        });

        JsonNode file = JsonNode.Parse(written)!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""
            [
              { "id": "a", "section": "S", "issue": "لون", "question": "Which?", "status": "picked", "answer": "Blue", "comment": "Calm", "followups": [
                { "id": "a1", "issue": "F", "question": "Shade?", "status": "custom", "answer": "Pale" }, { "id": "a2", "issue": "G", "status": "not_needed", "answer": "" }] },
              { "id": "b", "section": "S", "issue": "B", "status": "picked", "answer": 4, "unit": "GB" },
              { "id": "c", "section": "S", "issue": "C", "status": "batch", "answered_items": 1, "total_items": 2, "items": [
                { "id": "x", "label": "X", "answer": "Keep", "comment": "Short" }, { "id": "y", "label": "Y", "answer": "", "comment": "" }] },
              { "id": "d", "section": "S", "issue": "D", "status": "open", "answer": "" }
            ]
            """), file["answers"]), written);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""
            { "tool": "decision-wizard", "wizard_version": "1.1.3", "wizard_title": "Checkout", "exported_at": "2026-12-24T09:00:00.000Z", "total": 4, "answered": 2, "open": 2,
              "answered_by": { "id": 42, "name": "Mona" }, "finished_at": "2026-12-24T09:00:00.000Z" }
            """), file["meta"]), written);
        Assert.Contains("1.50", written);
        Assert.Contains("لون", written);

        WizardReading read = WizardFileReader.Read(written).Answers!;
        Assert.Equal(("Checkout", 2, 4), (read.Title, read.Answered, read.Total));
        Assert.Equal([WizardAnswerState.Answered, WizardAnswerState.Answered, WizardAnswerState.Table, WizardAnswerState.Open], read.Answers.Select(answer => answer.State));
        Assert.Equal([WizardAnswerState.Typed, WizardAnswerState.NotNeeded], read.Answers[0].FollowUps.Select(answer => answer.State));
        Assert.Equal(("4", "GB"), (read.Answers[1].Words, read.Answers[1].Unit));
        Assert.Equal([new WizardReadLine("X", "Keep", "Short"), new WizardReadLine("Y", "", "")], read.Answers[2].Lines);
    }

    [Fact]
    public void The_answers_file_is_named_after_the_round_and_a_long_name_keeps_its_ending()
    {
        Assert.Equal("checkout.v2.42.json", WizardAnswersFile.NameFor("checkout.v2.json", 42));

        string cut = WizardAnswersFile.NameFor(new string('a', 246) + "😀.json", 42);
        Assert.Equal(new string('a', 246) + ".42.json", cut);
    }

    private static string Round(string questions) => $$"""{ "config": { "title": "Checkout", "needs_wizard": "0.4.0" }, "questions": [{{questions}}] }""";
}
