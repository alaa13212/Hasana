namespace Hasana.Application.Decisions;

/// <summary>What changing a Recorded decision asks; the linked tasks the caller may not read stay linked whatever it says.</summary>
public sealed class RecordedDecisionEditForm : RecordedDecisionContentBase
{
    public long RecordedDecisionId { get; set; }

    /// <summary>The id of the newest entry of its history the caller saw.</summary>
    public long SeenChangeId { get; set; }

    /// <summary>A form holding what <paramref name="decision" /> says now.</summary>
    public static RecordedDecisionEditForm Of(RecordedDecisionView decision) => new()
    {
        RecordedDecisionId = decision.Summary.Id,
        SeenChangeId = decision.LatestChangeId,
        What = decision.Summary.What,
        Why = decision.Why,
        DeciderIds = decision.Summary.Deciders.Select(person => person.Id).ToList(),
        DecidedOn = decision.Summary.DecidedOn,
        TaskIds = decision.Tasks.Where(task => task.Id is not null).Select(task => task.Id!.Value).ToList(),
        SupersededDecisionIds = decision.Supersedes.Select(earlier => earlier.RecordedDecisionId).OfType<long>().ToList(),
        SupersededRequestIds = decision.Supersedes.Select(earlier => earlier.RequestId).OfType<long>().ToList(),
    };
}
