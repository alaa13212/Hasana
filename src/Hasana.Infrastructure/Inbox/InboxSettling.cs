using Hasana.Domain.Attachments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxSettling(HasanaDbContext db, IInboxStandingReader standings, IChangeActor actor, TimeProvider clock) : IInboxSettling
{
    /// <summary>The kinds that wait for somebody, whose items are settled when they are about a noted task.</summary>
    private static readonly NoticeKind[] TASK_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind) is { Subject: not InboxSubject.None, Answerer: not InboxAnswerer.Nobody }).ToArray();

    private static readonly NoticeKind[] RULE_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).Subject == InboxSubject.Rule).ToArray();

    private static readonly NoticeKind[] CHECK_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).Subject == InboxSubject.DailyCheck).ToArray();

    private static readonly NoticeKind[] MENTION_KINDS = Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).IsMention).ToArray();

    private readonly HashSet<long> _taskIds = [];
    private readonly HashSet<long> _ruleIds = [];
    private readonly HashSet<long> _checkIds = [];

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
                case Attachment { TaskId: { } taskId } attachment when db.Entry(attachment).Property(file => file.DeletedAt).IsModified:
                    _taskIds.Add(taskId);
                    break;
                case Rule rule when entry.State == EntityState.Modified:
                    _ruleIds.Add(rule.Id);
                    break;
                case DailyCheck check when entry.State == EntityState.Deleted || (check.Problem is null && db.Entry(check).Property(saved => saved.Problem).IsModified):
                    _checkIds.Add(check.Id);
                    break;
            }
        }
    }

    public async Task<bool> SettleNotedAsync(CancellationToken cancellationToken)
    {
        if (_taskIds.Count == 0 && _ruleIds.Count == 0 && _checkIds.Count == 0)
            return false;

        long[] taskIds = _taskIds.ToArray();
        long[] ruleIds = _ruleIds.ToArray();
        long[] checkIds = _checkIds.ToArray();
        Forget();
        List<InboxItem> asking = await db.InboxItems.AsNoTracking().Include(item => item.Task).Include(item => item.Rule)
            .Where(item => item.SeenAt == null && item.InFrontId == null && !db.InboxItems.Any(behind => behind.InFrontId == item.Id && MENTION_KINDS.Contains(behind.Kind)))
            .Where(item => (taskIds.Contains(item.TaskId!.Value) && TASK_KINDS.Contains(item.Kind)) || (ruleIds.Contains(item.RuleId!.Value) && RULE_KINDS.Contains(item.Kind))
                           || (checkIds.Contains(item.DailyCheckId!.Value) && CHECK_KINDS.Contains(item.Kind)))
            .ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, AskedStanding> read = await standings.ReadAsync(asking, cancellationToken);
        Dictionary<long, InboxItem> settled = asking.Where(item => read[item.Id].Standing.IsSettled && !IsClosedByAnother(item)).ToDictionary(item => item.Id);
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
        _checkIds.Clear();
    }

    /// <summary>Whether the item tells its recipient of a task still assigned to them that is closed, and the open change is not theirs.</summary>
    private bool IsClosedByAnother(InboxItem item) =>
        NoticeFacts.Of(item.Kind).Subject == InboxSubject.Assignment && item.Task is { IsClosed: true } task && task.AssigneeId == item.RecipientId && actor.PersonId != item.RecipientId;

    /// <summary>Whether the save closes or reopens the task, moves its Due date or it to another person, team or place in an Intake, or makes it a Milestone or none.</summary>
    private static bool HasMovedOn(EntityEntry<TaskItem> entry) =>
        entry.Property(task => task.ClosedAt).IsModified || entry.Property(task => task.AssigneeId).IsModified || entry.Property(task => task.AssigneeTeamId).IsModified
        || entry.Property(task => task.IntakeEnteredAt).IsModified || entry.Property(task => task.DueDate).IsModified || entry.Property(task => task.IsMilestone).IsModified;
}
