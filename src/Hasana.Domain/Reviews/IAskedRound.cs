namespace Hasana.Domain.Reviews;

/// <summary>A round that is asked of someone by a date, with the record of every ask.</summary>
public interface IAskedRound
{
    /// <summary>The date an answer is wanted by.</summary>
    DateOnly AnswerDate { get; }

    /// <summary>Every ask of the round, in no order.</summary>
    List<RoundAsk> Asks { get; }
}
