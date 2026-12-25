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
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A"] }""", WizardProblemKind.WrongRanking)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11"] }""", WizardProblemKind.WrongRanking)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A", "B"], "recommend": ["A"] }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A", "B"], "recommend": ["A", "A"] }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A", "B"], "recommend": "A" }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "rank", "options": ["A", "B"], "followups": [{ "id": "f", "title": "F", "options": ["A"] }] }""", WizardProblemKind.WrongFollowUp)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "bracket", "options": ["A", "B", "C"] }""", WizardProblemKind.WrongBracket)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "bracket", "options": ["A", "B", "C", "D"], "recommend": "Z" }""", WizardProblemKind.WrongRecommendation)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "type": "slider", "options": ["A"] }""", WizardProblemKind.UnknownType)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "video", "text": "Q" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "quote", "src": "Memo" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "table", "columns": ["A", "B"], "rows": [["1"]] }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "table", "rows": [] }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "image", "src": "javascript:alert(1)" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "image", "text": "No picture" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "clip", "text": "" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "image", "src": "data:image/svg+xml;base64,PHN2Zy8+" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "image", "src": "data:text/html;base64,PGI+" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": [{ "kind": "image", "src": "data:image/png;base64,not data" }] }""", WizardProblemKind.WrongEvidence)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "detail": { "kind": "note", "text": "N" } }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "id": "b", "section": "S", "title": "T", "options": ["A"], "extra": [{ "label": "More", "blocks": [{ "kind": "clip" }] }] }""", WizardProblemKind.WrongEvidence)]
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
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "issue": "T", "status": "ranked", "answer": "A" }] }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "issue": "T", "status": "picked", "answer": "A", "matches": [{ "round": 1, "pair": ["A", "B"], "winner": "C" }] }] }""", WizardProblemKind.WrongPart)]
    [InlineData("""{ "meta": { "tool": "decision-wizard" }, "answers": [{ "issue": "T", "status": "picked", "answer": "A", "matches": [{ "round": 6, "pair": ["A", "B"], "winner": "A" }] }] }""", WizardProblemKind.WrongPart)]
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
        const int around = 3;
        const int maxDepth = 64;
        string source = Nested(maxDepth - around);
        WizardFinish finish = new(WizardFileReader.Read(source).Round!, new WizardReplies([]), source) { PersonId = 42, PersonName = "Mona", At = DateTimeOffset.UnixEpoch };

        Assert.Equal(1, WizardFileReader.Read(WizardAnswersWriter.Write(finish)).Answers!.Total);
        Assert.Null(WizardFileReader.Read(Nested(maxDepth - around + 1)).Round);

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

    [Fact]
    public void Evidence_and_popups_are_read_whole_and_only_a_picture_in_the_file_is_one_to_show()
    {
        WizardQuestion question = WizardFileReader.Read(Round("""
            { "id": "a", "section": "S", "title": "A", "options": ["Yes"],
              "detail": [{ "kind": "quote", "src": "Memo", "text": "Ship it" }, { "kind": "code", "src": "src/App.cs", "text": "  a < b;" }, { "kind": "stake", "text": "A year" },
                         { "kind": "image", "src": "data:image/png;base64,iVBORw0KGgo=", "text": "The cart" }, { "kind": "image", "src": "https://art.example/1.png" }],
              "extra": [{ "label": "Costs", "blocks": [{ "kind": "table", "title": "Fees", "columns": ["Name", "Fee"], "rows": [["PayA", 2.90], ["PayB", null]] }, { "kind": "text", "text": "Yearly" }] }, { "label": "Nothing", "blocks": [] }],
              "followups": [{ "id": "a1", "title": "F", "options": ["Yes"], "extra": { "blocks": [{ "kind": "note", "text": "Later" }] } }] }
            """)).Round!.Questions[0];

        Assert.Equal([WizardEvidenceKind.Quote, WizardEvidenceKind.Code, WizardEvidenceKind.Stake, WizardEvidenceKind.Picture, WizardEvidenceKind.Picture], question.Evidence.Select(piece => piece.Kind));
        Assert.Equal([("Memo", "Ship it"), ("src/App.cs", "  a < b;")], question.Evidence.Take(2).Select(piece => (piece.Source!, piece.Text)));
        Assert.Equal([("data:image/png;base64,iVBORw0KGgo=", null), (null, "https://art.example/1.png")], question.Evidence.Skip(3).Select(piece => (piece.Picture, piece.Address)));
        WizardPopup popup = Assert.Single(question.Popups);
        Assert.Equal(("Costs", "Fees", "Yearly"), (popup.Label, popup.Evidence[0].Text, popup.Evidence[1].Text));
        Assert.Equal(["Name", "Fee"], popup.Evidence[0].Columns);
        Assert.Equal<IEnumerable<string>>([["PayA", "2.90"], ["PayB", ""]], popup.Evidence[0].Rows);
        WizardPopup inFollowUp = Assert.Single(question.FollowUps[0].Popups);
        Assert.Equal((null, "Later"), (inFollowUp.Label, inFollowUp.Evidence[0].Text));
    }

    [Fact]
    public void Evidence_with_nothing_in_it_is_left_out()
    {
        WizardQuestion question = WizardFileReader.Read(Round("""
            { "id": "a", "section": "S", "title": "A", "options": ["Yes"],
              "detail": [{ "kind": "note", "text": "" }, { "kind": "text", "text": "Kept" }, { "kind": "code" }, { "kind": "quote", "text": " ", "src": "" }, { "kind": "image", "text": "" }],
              "extra": [{ "label": "Nothing", "blocks": [{ "kind": "stake", "text": "" }] }] }
            """)).Round!.Questions[0];

        Assert.Equal("Kept", Assert.Single(question.Evidence).Text);
        Assert.Empty(question.Popups);
    }

    [Theory]
    [InlineData(1_000, 1, true)]
    [InlineData(1_001, 1, false)]
    [InlineData(199, 1_000, true)]
    [InlineData(200, 1_000, false)]
    public void A_table_larger_than_the_viewer_shows_is_wrong_evidence(int rows, int columns, bool isRead)
    {
        string row = $"[{string.Join(',', Enumerable.Repeat("1", columns))}]";
        string table = $$"""{ "kind": "table", "columns": {{row}}, "rows": [{{string.Join(',', Enumerable.Repeat(row, rows))}}] }""";

        AssertReads(isRead, $$""" "detail": [{{table}}] """);
        AssertReads(isRead, $$""" "extra": { "blocks": [{{table}}] } """);
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(26, false)]
    public void A_question_holds_only_so_many_pieces_of_evidence_with_those_of_its_popups(int inPopup, bool isRead) =>
        AssertReads(isRead, $$""" "detail": [{{Notes(25)}}], "extra": { "blocks": [{{Notes(inPopup)}}] } """);

    [Theory]
    [InlineData(4, "", 3, "A-B")]
    [InlineData(4, "B,C", 3, "B-C")]
    [InlineData(4, "B,C,B", 3, "B")]
    [InlineData(5, "", 4, "D-E")]
    [InlineData(5, "E", 4, "A-E")]
    [InlineData(5, "E,E", 4, "B-C")]
    [InlineData(5, "E,E,C", 4, "E-C")]
    [InlineData(6, "C", 5, "E-F")]
    [InlineData(6, "C,F", 5, "A-C")]
    [InlineData(6, "C,F,A", 5, "B-F")]
    [InlineData(6, "C,F,A,B,B", 5, "B")]
    [InlineData(7, "B,D,F", 6, "A-B")]
    [InlineData(4, "C", 0, null)]
    [InlineData(4, "A,C,A,A", 0, null)]
    public void A_bracket_pairs_options_in_their_order_and_the_first_skip_round_one_when_they_are_no_power_of_two(int count, string winners, int matches, string? standing)
    {
        List<WizardOption> options = Enumerable.Range(0, count).Select(index => new WizardOption(((char)('A' + index)).ToString(), null)).ToList();

        WizardBracket? bracket = WizardBracket.Play(options, winners.Split(',', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal((matches, standing), (bracket?.Matches ?? 0, bracket?.Winner ?? (bracket?.Next is { } next ? $"{next.First}-{next.Second}" : null)));
    }

    [Theory]
    [InlineData("r", "A,B,C", "", null, null, true)]
    [InlineData("r", "C,A,B", "", null, null, true)]
    [InlineData("r", "A,B", "", null, null, false)]
    [InlineData("r", "A,B,B", "", null, null, false)]
    [InlineData("r", "A,B,C", "", null, "Mine", false)]
    [InlineData("r", null, "", "A", null, false)]
    [InlineData("r", null, "", null, "Mine", true)]
    [InlineData("k", null, "A", null, null, true)]
    [InlineData("k", null, "A,D,D", "D", null, true)]
    [InlineData("k", null, "A,D,D", "A", null, false)]
    [InlineData("k", null, "A,D,D", null, null, false)]
    [InlineData("k", null, "A", "A", null, false)]
    [InlineData("k", null, "", "A", null, false)]
    [InlineData("k", null, "C", null, null, false)]
    [InlineData("k", null, "A", null, "Mine", false)]
    [InlineData("k", null, "", null, "Mine", true)]
    [InlineData("k", "A,B,C,D", "", null, null, false)]
    [InlineData("a", "A,B", "", null, null, false)]
    [InlineData("a", null, "A", "A", null, false)]
    public void An_order_is_taken_only_whole_and_a_bracket_only_as_far_as_its_matches_go(string question, string? order, string winners, string? choice, string? typed, bool isTaken)
    {
        WizardRound round = WizardFileReader.Read(Round("""
            { "id": "a", "section": "S", "title": "A", "options": ["A", "B"] },
            { "id": "r", "section": "S", "title": "R", "type": "rank", "options": ["A", "B", "C"] },
            { "id": "k", "section": "S", "title": "K", "type": "bracket", "options": ["A", "B", "C", "D"] }
            """)).Round!;

        Assert.Equal(isTaken, round.Takes(new WizardReply(question) { Order = order?.Split(','), Winners = winners.Split(',', StringSplitOptions.RemoveEmptyEntries), Choice = choice, Typed = typed }));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("no json", "NotJson")]
    [InlineData("[1]", "NotRound")]
    [InlineData("""{ "config": { "needs_wizard": "new" }, "questions": [] }""", "MissingTitle,WrongVersion,NoQuestions")]
    [InlineData("""{ "config": { "title": "T" }, "questions": [{ "id": "a", "section": "S", "title": "A" }, { "id": "b", "section": "S", "title": "B", "options": ["One"] }, { "id": "b", "section": "S", "title": "C", "options": ["One"] }] }""", "MissingOptions 1,RepeatedId 3")]
    public void Everything_that_keeps_a_file_from_being_a_round_is_found_at_once(string text, string found) =>
        Assert.Equal(found, string.Join(',', WizardFileReader.FindProblems(text.Length > 0 ? text : Round(CHOICE)).Select(problem => problem.QuestionNumber is { } number ? $"{problem.Kind} {number}" : $"{problem.Kind}")));

    [Fact]
    public void Orders_and_matches_are_written_as_the_wizard_writes_them_and_read_back()
    {
        const string bracket = """ "section": "S", "type": "bracket", "options": ["A", "B", "C", "D", "E"] }""";
        string source = Round($$"""
            { "id": "r", "section": "S", "title": "R", "type": "rank", "options": [{ "label": "A", "text": "First" }, "B"], "recommend": ["B", "A"] },
            { "id": "o", "section": "S", "title": "O", "type": "rank", "options": ["A", "B"] },
            { "id": "k", "title": "K", "recommend": "A", {{bracket}},
            { "id": "h", "title": "H", {{bracket}}
            """);
        WizardRound round = WizardFileReader.Read(source).Round!;
        WizardReplies replies = new([
            new WizardReply("r") { Order = ["B", "A"], Note = "Sure" }, new WizardReply("k") { Winners = ["E", "E", "C", "C"], Choice = "C" }, new WizardReply("h") { Winners = ["D"], Note = "Not done" },
        ]);

        string written = WizardAnswersWriter.Write(new WizardFinish(round, replies, source) { PersonId = 42, PersonName = "Mona", At = DateTimeOffset.UnixEpoch });

        Assert.Equal(["B", "A"], round.Questions[0].RecommendedOrder);
        Assert.Equal(2, replies.CountIn(round));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""
            [
              { "id": "r", "section": "S", "issue": "R", "status": "ranked", "answer": ["B", "A"], "comment": "Sure" },
              { "id": "o", "section": "S", "issue": "O", "status": "open", "answer": "" },
              { "id": "k", "section": "S", "issue": "K", "status": "picked", "answer": "C", "matches": [{ "round": 1, "pair": ["D", "E"], "winner": "E" }, { "round": 2, "pair": ["A", "E"], "winner": "E" },
                { "round": 2, "pair": ["B", "C"], "winner": "C" }, { "round": 3, "pair": ["E", "C"], "winner": "C" }] },
              { "id": "h", "section": "S", "issue": "H", "status": "open", "answer": "", "matches": [{ "round": 1, "pair": ["D", "E"], "winner": "D" }], "comment": "Not done" }
            ]
            """), JsonNode.Parse(written)!["answers"]), written);
        WizardReading read = WizardFileReader.Read(written).Answers!;
        Assert.Equal((2, 4), (read.Answered, read.Total));
        Assert.Equal((WizardAnswerState.Ranked, "", "Sure"), (read.Answers[0].State, read.Answers[0].Words, read.Answers[0].Note));
        Assert.Equal(["B", "A"], read.Answers[0].Order);
        Assert.Equal(("C", new WizardMatch(3, "E", "C", "C"), "E"), (read.Answers[2].Words, read.Answers[2].Matches[^1], read.Answers[2].Matches[^1].Loser));
        Assert.Equal((WizardAnswerState.Open, 1), (read.Answers[3].State, read.Answers[3].Matches.Count));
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

    private static string Notes(int count) => string.Join(',', Enumerable.Repeat("""{ "kind": "note", "text": "N" }""", count));

    /// <summary>Checks that a question with <paramref name="parts" /> is read, or else refused as wrong evidence.</summary>
    private static void AssertReads(bool isRead, string parts) =>
        Assert.Equal(isRead ? null : WizardProblemKind.WrongEvidence, WizardFileReader.Read(Round($$"""{ "id": "a", "section": "S", "title": "A", "options": ["Yes"], {{parts}} }""")).Problem?.Kind);

    private static string Round(string questions) => $$"""{ "config": { "title": "Checkout", "needs_wizard": "0.4.0" }, "questions": [{{questions}}] }""";
}
