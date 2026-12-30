using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxSettling(HasanaDbContext db, IInboxStandingReader standings, TimeProvider clock) : IInboxSettling
{
    /// <summary>The kinds that wait for somebody over a task.</summary>
    private static readonly NoticeKind[] TASK_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind) is { Subject: not InboxSubject.None, Answerer: not InboxAnswerer.Nobody }).ToArray();

    private static readonly NoticeKind[] RULE_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).Subject == InboxSubject.Rule).ToArray();

    private readonly HashSet<long> _taskIds = [];
    private readonly HashSet<long> _ruleIds = [];

    public void Note()
    {
        foreach (EntityEntry entry in db.ChangeTracker.TrackedEntries().Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            switch (entry.Entity)
            {
                case TaskItem task when entry.State == EntityState.Modified && HasMovedOn(db.Entry(task)):
                    _taskIds.Add(task.Id);
                    break;
                case WorkReview or DecisionRequest or WizardAsk or TaskWizardRound:
                    _taskIds.Add(((ITaskScoped)entry.Entity).TaskId);
                    break;
                case WizardAnswersFile { Attachment.TaskId: { } taskId }:
                    _taskIds.Add(taskId);
                    break;
                case Rule rule when entry.State == EntityState.Modified:
                    _ruleIds.Add(rule.Id);
                    break;
            }
        }
    }

    public async Task<bool> SettleNotedAsync(CancellationToken cancellationToken)
    {
        if (_taskIds.Count == 0 && _ruleIds.Count == 0)
            return false;

        long[] taskIds = _taskIds.ToArray();
        long[] ruleIds = _ruleIds.ToArray();
        Forget();
        List<InboxItem> asking = await db.InboxItems.AsNoTracking().Include(item => item.Task).Include(item => item.Rule)
            .Where(item => item.SeenAt == null && item.InFrontId == null)
            .Where(item => (taskIds.Contains(item.TaskId!.Value) && TASK_KINDS.Contains(item.Kind)) || (ruleIds.Contains(item.RuleId!.Value) && RULE_KINDS.Contains(item.Kind)))
            .ToListAsync(cancellationToken);
        Dictionary<long, InboxItem> settled = [];
        foreach (IGrouping<long, InboxItem> own in asking.GroupBy(item => item.RecipientId))
        {
            IReadOnlyDictionary<long, AskedStanding> read = await standings.ReadAsync(own.Key, own.ToList(), cancellationToken);
            foreach (InboxItem item in own.Where(item => read[item.Id].Standing.IsSettled))
                settled.Add(item.Id, item);
        }

        if (settled.Count == 0)
            return false;

        long[] settledIds = settled.Keys.ToArray();
        await db.HoldInboxItemsAsync(settledIds, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in (await db.InboxItems.Where(item => settledIds.Contains(item.Id)).ToListAsync(cancellationToken)).Where(item => item.StandsAs(settled[item.Id])))
            item.MarkSeen(now);

        return true;
    }

    public void Forget()
    {
        _taskIds.Clear();
        _ruleIds.Clear();
    }

    /// <summary>Whether the save closes or reopens the task, or moves it to another person, team or place in an Intake.</summary>
    private static bool HasMovedOn(EntityEntry<TaskItem> entry) =>
        entry.Property(task => task.ClosedAt).IsModified || entry.Property(task => task.AssigneeId).IsModified || entry.Property(task => task.AssigneeTeamId).IsModified
        || entry.Property(task => task.IntakeEnteredAt).IsModified;
}
