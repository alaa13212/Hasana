using System.Text.Json;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Reads what an answers file says, ending at the first thing that could only be half shown.</summary>
internal static class WizardAnswersReader
{
    /// <summary>Reads the answers of the file <paramref name="root" />.</summary>
    public static WizardReading Read(JsonElement root) =>
        new(root.PartOf("meta")?.FilledWordsOf("wizard_title"), root.ListOf("answers").Select(ReadAnswer).ToList());

    private static WizardReadAnswer ReadAnswer(JsonElement answer)
    {
        if (answer.PartOf("matches") is not null)
            throw new WizardFileException(new WizardProblem(WizardProblemKind.Bracket));

        WizardAnswerState state = StateOf(answer);
        return new WizardReadAnswer(answer.FilledWordsOf("issue") ?? answer.FilledWordsOf("question") ?? throw WizardJsonExtensions.Wrong(), state)
        {
            Section = answer.FilledWordsOf("section"),
            Question = answer.FilledWordsOf("question"),
            Words = state is WizardAnswerState.Answered or WizardAnswerState.Typed ? WordsOf(answer) : string.Empty,
            Unit = answer.FilledWordsOf("unit"),
            Note = answer.FilledWordsOf("comment"),
            Lines = state == WizardAnswerState.Table ? answer.ListOf("items").Select(ReadLine).ToList() : [],
            FollowUps = answer.ListOf("followups").Select(ReadAnswer).ToList(),
        };
    }

    private static WizardReadLine ReadLine(JsonElement line) => new(line.FilledWordsOf("label") ?? throw WizardJsonExtensions.Wrong(), WordsOf(line), line.WordsOf("comment") ?? string.Empty);

    private static WizardAnswerState StateOf(JsonElement answer) => answer.WordsOf("status") switch
    {
        WizardFormat.STATUS_PICKED => WizardAnswerState.Answered,
        WizardFormat.STATUS_TYPED => WizardAnswerState.Typed,
        WizardFormat.STATUS_TABLE => WizardAnswerState.Table,
        WizardFormat.STATUS_OPEN => WizardAnswerState.Open,
        WizardFormat.STATUS_NOT_NEEDED => WizardAnswerState.NotNeeded,
        WizardFormat.STATUS_RANKED => throw new WizardFileException(new WizardProblem(WizardProblemKind.Ranking)),
        _ => throw WizardJsonExtensions.Wrong(),
    };

    private static string WordsOf(JsonElement answer) => answer.PartOf("answer") switch
    {
        null => string.Empty,
        { ValueKind: JsonValueKind.Number } number => number.GetRawText(),
        { } words => words.ReadWords(),
    };
}
