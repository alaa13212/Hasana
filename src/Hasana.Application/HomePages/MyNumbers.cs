using System.Text.Json.Serialization;

namespace Hasana.Application.HomePages;

/// <summary>
///     How much work a person has: their open tasks, those of them that are late or wait on others, the tasks they completed within
///     <see cref="NumberFilters.COMPLETED_DAYS" /> days, the reviews, decisions and Wizard round answers they owe, and the stalled ones
///     they have to ask somebody else for.
/// </summary>
public sealed record MyNumbers(int OpenCount, int LateCount, int CompletedCount, int OwedCount, int WaitingCount)
{
    /// <summary>Whether there is nothing to count.</summary>
    [JsonIgnore]
    public bool IsNone => (OpenCount, LateCount, CompletedCount, OwedCount, WaitingCount) == default;

    /// <summary>The numbers <paramref name="readout" /> counted.</summary>
    public static MyNumbers From(MyNumbersReadout readout) => new(readout.Open, readout.Late, readout.Completed, readout.Owed, readout.Waiting);
}
