namespace Hasana.Application.HomePages;

/// <summary>
///     How much work a person has: their open tasks, those of them that are late or wait on others, the tasks they completed within
///     <see cref="NumberFilters.COMPLETED_DAYS" /> days, and the reviews, decisions and Wizard round answers they owe.
/// </summary>
public sealed record MyNumbers(int OpenCount, int LateCount, int CompletedCount, int OwedCount, int WaitingCount)
{
    /// <summary>The numbers <paramref name="readout" /> counted.</summary>
    public static MyNumbers From(MyNumbersReadout readout) => new(readout.Open, readout.Late, readout.Completed, readout.Owed, readout.Waiting);
}
