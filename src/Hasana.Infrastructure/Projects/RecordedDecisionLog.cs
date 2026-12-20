using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Projects;

internal sealed class RecordedDecisionLog(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : IRecordedDecisionLog
{
    public RecordedDecisionChange Record(RecordedDecision decision, RecordedDecisionChangeKind kind)
    {
        RecordedDecisionChange entry = New(kind);
        decision.Changes.Add(entry);
        return entry;
    }

    public RecordedDecisionChange Record(long decisionId, RecordedDecisionChangeKind kind)
    {
        RecordedDecisionChange entry = New(kind);
        entry.DecisionId = decisionId;
        db.RecordedDecisionChanges.Add(entry);
        return entry;
    }

    private RecordedDecisionChange New(RecordedDecisionChangeKind kind) =>
        new() { Kind = kind, ActorId = actor.RequirePersonId(), IsByAgent = actor.IsAgent, At = clock.GetUtcNow() };
}
