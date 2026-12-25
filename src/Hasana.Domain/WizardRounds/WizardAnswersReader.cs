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
        WizardAnswerState state = StateOf(answer);
        return new WizardReadAnswer(answer.FilledWordsOf("issue") ?? answer.FilledWordsOf("question") ?? throw WizardJsonExtensions.Wrong(), state)
        {
            Section = answer.FilledWordsOf("section"),
            Question = answer.FilledWordsOf("question"),
            Words = state is WizardAnswerState.Answered or WizardAnswerState.Typed ? WordsOf(answer) : string.Empty,
            Order = state == WizardAnswerState.Ranked ? ReadOrder(answer) : [],
            Matches = answer.ListOf("matches").Select(ReadMatch).ToList(),
            Unit = answer.FilledWordsOf("unit"),
            Note = answer.FilledWordsOf("comment"),
            IsByAgent = answer.FlagOf(WizardFormat.BY_AGENT, false),
            Lines = state == WizardAnswerState.Table ? answer.ListOf("items").Select(ReadLine).ToList() : [],
            FollowUps = answer.ListOf("followups").Select(ReadAnswer).ToList(),
        };
    }

    private static List<string> ReadOrder(JsonElement answer) =>
        answer.ListOf("answer").Select(WizardJsonExtensions.ReadWords).ToList() is [_, ..] order ? order : throw WizardJsonExtensions.Wrong();

    private static WizardMatch ReadMatch(JsonElement match)
    {
        if (match.NumberOf("round") is not ({ } round and >= 1 and <= WizardFormat.MAX_ROUNDS) || match.ListOf("pair").Select(WizardJsonExtensions.ReadWords).ToList() is not [var first, var second])
            throw WizardJsonExtensions.Wrong();

        string? winner = match.WordsOf("winner");
        return winner == first || winner == second ? new WizardMatch((int)round, first, second, winner) : throw WizardJsonExtensions.Wrong();
    }

    private static WizardReadLine ReadLine(JsonElement line) => new(line.FilledWordsOf("label") ?? throw WizardJsonExtensions.Wrong(), WordsOf(line), line.WordsOf("comment") ?? string.Empty) { IsByAgent = line.FlagOf(WizardFormat.BY_AGENT, false) };

    private static WizardAnswerState StateOf(JsonElement answer) => answer.WordsOf("status") switch
    {
        WizardFormat.STATUS_PICKED => WizardAnswerState.Answered,
        WizardFormat.STATUS_TYPED => WizardAnswerState.Typed,
        WizardFormat.STATUS_TABLE => WizardAnswerState.Table,
        WizardFormat.STATUS_OPEN => WizardAnswerState.Open,
        WizardFormat.STATUS_NOT_NEEDED => WizardAnswerState.NotNeeded,
        WizardFormat.STATUS_RANKED => WizardAnswerState.Ranked,
        _ => throw WizardJsonExtensions.Wrong(),
    };

    private static string WordsOf(JsonElement answer) => answer.PartOf("answer") switch
    {
        null => string.Empty,
        { ValueKind: JsonValueKind.Number } number => number.GetRawText(),
        { } words => words.ReadWords(),
    };
}
