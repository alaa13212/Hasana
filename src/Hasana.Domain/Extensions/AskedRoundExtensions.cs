using Hasana.Domain.Reviews;

namespace Hasana.Domain.Extensions;

/// <summary>Keeps the record of a round's asks.</summary>
public static class AskedRoundExtensions
{
    /// <summary>Ends the open ask of <paramref name="askee" />, if any.</summary>
    public static void EndAsk(this IAskedRound round, Askee askee, AskEnd end) => round.OpenAsks().FirstOrDefault(ask => ask.Askee == askee)?.End(end);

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
            RoundAsk? ask = round.Asks.FirstOrDefault(asked => asked.Askee == askee && asked.Ending is null or AskEnding.Cancelled);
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

    private static List<RoundAsk> OpenAsks(this IAskedRound round) => round.Asks.Where(ask => ask.EndedAt is null).ToList();
}
