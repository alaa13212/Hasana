using Hasana.Domain.Reviews;

namespace Hasana.Domain.Extensions;

/// <summary>Keeps the record of a round's asks.</summary>
public static class AskedRoundExtensions
{
    /// <summary>Ends the open ask of <paramref name="askee" />, if any.</summary>
    public static void EndAsk(this IAskedRound round, Askee askee, AskEnd end) => round.OpenAsks().FirstOrDefault(ask => ask.Askee == askee)?.End(end);

    /// <summary>
    ///     Ends the open ask that <paramref name="passing" /> hands on, if any, and asks whoever it reaches in its place, unless no answer is waited for from
    ///     them or they have an ask of their own in the round that opens again.
    /// </summary>
    public static void PassAsk(this IAskedRound round, AskPassing passing)
    {
        if (round.OpenAsks().FirstOrDefault(ask => ask.Askee == passing.From) is not { } passed)
            return;

        passed.End(new AskEnd(passing.Ending, passing.Moment.At));
        if (passing.IsAwaited && round.AskToOpen(passing.To) is null)
            round.Asks.Add(passed.PassTo(passing.To, passing.Moment));
    }

    /// <summary>Ends every open ask as <paramref name="end" /> says.</summary>
    public static void EndAsks(this IAskedRound round, AskEnd end)
    {
        foreach (RoundAsk ask in round.OpenAsks())
            ask.End(end);
    }

    /// <summary>Keeps the answer <paramref name="askee" /> gave at <paramref name="at" /> on their last ask when that was settled without it.</summary>
    public static void AnswerSettledAsk(this IAskedRound round, Askee askee, DateTimeOffset at)
    {
        if (round.Asks.Where(ask => ask.Askee == askee).MaxBy(ask => ask.AskedAt) is { Ending: AskEnding.Settled } settled)
            settled.AnswerSettled(at);
    }

    /// <summary>Waits again on <paramref name="askee" />, who took back the answer to their last ask, as if they had not answered.</summary>
    public static void ReopenAnsweredAsk(this IAskedRound round, Askee askee)
    {
        if (round.Asks.Where(ask => ask.Askee == askee).MaxBy(ask => ask.AskedAt) is { Ending: AskEnding.Answered } answered)
            answered.Await(round.AnswerDate);
    }

    /// <summary>
    ///     Ends the open asks of those no longer waited for, and asks those waited for who have none open, opening again an ask that was
    ///     cancelled in the same round.
    /// </summary>
    public static void FollowAsks(this IAskedRound round, AskStanding standing)
    {
        foreach (RoundAsk ask in round.OpenAsks().Where(ask => !standing.Waited.Contains(ask.Askee)))
        {
            AskEnd end = standing.EndOf(ask.Askee);
            ask.End(end);
            ask.IsPassedOn = end.Ending == AskEnding.Settled && standing.Waited.Count > 0;
        }

        foreach (Askee askee in standing.Waited)
        {
            RoundAsk? ask = round.AskToOpen(askee);
            if (ask is null)
            {
                ask = RoundAsk.Of(askee, standing.Moment);
                round.Asks.Add(ask);
            }

            ask.Await(round.AnswerDate);
        }

        if (standing.Waited.Count == 0)
            return;

        foreach (RoundAsk ask in round.Asks)
            ask.NoteWaitedOn();
    }

    /// <summary>The ask of <paramref name="askee" /> that is open or opens again when they are waited for; null when they are asked anew.</summary>
    private static RoundAsk? AskToOpen(this IAskedRound round, Askee askee) =>
        round.Asks.FirstOrDefault(asked => asked.Askee == askee && asked.Ending is null or AskEnding.Cancelled);

    private static List<RoundAsk> OpenAsks(this IAskedRound round) => round.Asks.Where(ask => ask.EndedAt is null).ToList();
}
