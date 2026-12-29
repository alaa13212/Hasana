using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Rules;

/// <summary>Reads what the changes a save is about to write do to tasks. A change of a task itself that undoes an earlier one is left out, and so is the return of a task with a removed section. A new subtask is told as added with no project, which is every project that lists a task above it.</summary>
internal static class SavedHappenings
{
    public static IEnumerable<NotedHappening> Read(ChangeTracker tracker)
    {
        HashSet<long> undone = UndoneIn(tracker);
        HashSet<long> restoredIds = tracker.TrackedEntries<RemovedSection>().Where(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity.Id).ToHashSet();
        return tracker.TrackedEntries<TaskHome>().Where(home => home.Entity.SectionId is not { } sectionId || !restoredIds.Contains(sectionId)).SelectMany(OfHome)
            .Concat(OfTasks(tracker, undone))
            .Concat(OfFields(tracker))
            .Concat(OfTags(tracker))
            .Concat(OfForms(tracker))
            .Concat(OfReturns(tracker, undone))
            .ToList();
    }

    private static IEnumerable<NotedHappening> OfHome(EntityEntry<TaskHome> home)
    {
        TaskHome place = home.Entity;
        if (home.State == EntityState.Added)
            yield return new NotedHappening(() => place.TaskId, new TaskHappening(RuleTriggerKind.AddedToProject, place.ProjectId));

        bool isMoved = home.State == EntityState.Added || home.State == EntityState.Modified && home.Property(item => item.SectionId).IsModified;
        if (isMoved && place.SectionId is { } sectionId)
            yield return new NotedHappening(() => place.TaskId, new TaskHappening(RuleTriggerKind.MovedToSection, place.ProjectId, sectionId));
    }

    /// <summary>The tasks whose last change the save undoes.</summary>
    private static HashSet<long> UndoneIn(ChangeTracker tracker) =>
        tracker.TrackedEntries<UndoableChangeBase>().Where(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity.TaskId).ToHashSet();

    /// <summary>The tasks that come back to a person.</summary>
    private static IEnumerable<NotedHappening> OfReturns(ChangeTracker tracker, HashSet<long> undone) =>
        tracker.TrackedEntries<MyTaskPlace>()
            .Where(entry => entry.Entity.IsBack && !undone.Contains(entry.Entity.TaskId) && (entry.State == EntityState.Added || entry.State == EntityState.Modified && entry.Property(place => place.IsBack).IsModified))
            .Select(entry => new NotedHappening(() => entry.Entity.TaskId, new TaskHappening(RuleTriggerKind.BackToMe) { PersonId = entry.Entity.PersonId }));

    private static IEnumerable<NotedHappening> OfTasks(ChangeTracker tracker, HashSet<long> undone) =>
        tracker.TrackedEntries<TaskItem>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified && !undone.Contains(entry.Entity.Id))
            .SelectMany(entry => OfTask(entry).Select(happening => new NotedHappening(() => entry.Entity.Id, happening)));

    private static IEnumerable<TaskHappening> OfTask(EntityEntry<TaskItem> entry)
    {
        TaskItem task = entry.Entity;
        TaskItem? before = entry.State == EntityState.Added ? null : (TaskItem)entry.OriginalValues.ToObject();
        if (before is null && (task.ParentId ?? task.Parent?.Id) is not null)
            yield return new TaskHappening(RuleTriggerKind.AddedToProject);

        if (before is not null && entry.Property(item => item.Status).IsModified)
            yield return new TaskHappening(RuleTriggerKind.StatusSet, Status: task.Status);

        if (task.AssigneeId is { } personId && personId != before?.AssigneeId)
        {
            yield return new TaskHappening(RuleTriggerKind.AssignedToPerson) { PersonId = personId };
            yield return new TaskHappening(RuleTriggerKind.NewlyMine) { PersonId = personId, Change = RuleTriggerChoice.Assigned };
        }

        if (task.AssigneeTeamId is { } teamId)
        {
            bool isOtherTeam = teamId != before?.AssigneeTeamId;
            if (isOtherTeam)
                yield return new TaskHappening(RuleTriggerKind.AssignedToTeam) { TeamId = teamId };

            if (task.IsInIntake && (isOtherTeam || before is not { IsInIntake: true }))
                yield return new TaskHappening(RuleTriggerKind.LandedInIntake) { TeamId = teamId, Change = LandingOf(entry) };
        }

        if (before is { TriageTargetRemindedAt: null } && task.TriageTargetRemindedAt is not null)
            yield return new TaskHappening(RuleTriggerKind.TriageTargetPassed);

        foreach (RuleDate date in RuleDateExtensions.OF_TASK)
        {
            if (ChangeOf(before is null ? null : date.Of(before), date.Of(task)) is { } change)
                yield return new TaskHappening(RuleTriggerKind.DateChanged) { Date = date, Change = change };
        }
    }

    /// <summary>Which of <see cref="RuleHolder.LANDINGS" /> brought the task of <paramref name="entry" /> to an Intake, as its history says in the same change.</summary>
    private static RuleTriggerChoice LandingOf(EntityEntry<TaskItem> entry)
    {
        TaskItem task = entry.Entity;
        List<EntityEntry<TaskActivity>> history = entry.Context.ChangeTracker.TrackedEntries<TaskActivity>().Where(item => item.Entity.Task == task || task.Id != 0 && item.Entity.TaskId == task.Id).ToList();
        if (history.Exists(item => item.Entity.Kind == ActivityKind.CreatedThroughForm))
            return RuleTriggerChoice.ByForm;

        return history.Where(item => item.State == EntityState.Added).Select(item => item.Entity.Kind switch
        {
            ActivityKind.Forwarded => RuleTriggerChoice.Forwarded,
            ActivityKind.HandedOff => RuleTriggerChoice.HandedOff,
            ActivityKind.ReturnedToIntake or ActivityKind.ReturnedOnApprovalToIntake => RuleTriggerChoice.Returned,
            _ => RuleTriggerChoice.Assigned,
        }).FirstOrDefault(way => way != RuleTriggerChoice.Assigned, RuleTriggerChoice.Assigned);
    }

    private static IEnumerable<NotedHappening> OfFields(ChangeTracker tracker)
    {
        List<EntityEntry<TaskFieldValue>> values = tracker.TrackedEntries<TaskFieldValue>().ToList();
        Dictionary<(long TaskId, long FieldId), TaskFieldValue> replaced = values.Where(entry => entry.State == EntityState.Deleted)
            .ToDictionary(entry => (entry.Entity.TaskId, entry.Entity.CustomFieldId), entry => entry.Entity);
        foreach (EntityEntry<TaskFieldValue> entry in values)
        {
            TaskFieldValue value = entry.Entity;
            if (entry.State == EntityState.Added)
            {
                replaced.Remove((value.TaskId, value.CustomFieldId), out TaskFieldValue? before);
                if (ChangeOf(AnswerIn(before), AnswerIn(value)) is { } change)
                    yield return OfField(value, change);
            }
        }

        foreach (TaskFieldValue cleared in replaced.Values)
            yield return OfField(cleared, RuleTriggerChoice.Cleared);
    }

    private static NotedHappening OfField(TaskFieldValue value, RuleTriggerChoice change) =>
        new(() => value.TaskId, new TaskHappening(RuleTriggerKind.FieldChanged)
        {
            FieldId = value.CustomFieldId,
            OptionId = change == RuleTriggerChoice.Cleared ? null : value.OptionId,
            Change = change,
        });

    private static FieldAnswer? AnswerIn(TaskFieldValue? value) => value is null ? null : new FieldAnswer(value.Text, value.Number, value.OptionId);

    private static IEnumerable<NotedHappening> OfTags(ChangeTracker tracker)
    {
        ILookup<EntityState, TaskTag> tags = tracker.TrackedEntries<TaskTag>().ToLookup(entry => entry.State, entry => entry.Entity);
        return OfTags(tags[EntityState.Added].ExceptBy(tags[EntityState.Deleted].Select(KeyOf), KeyOf), RuleTriggerKind.TagAdded)
            .Concat(OfTags(tags[EntityState.Deleted].ExceptBy(tags[EntityState.Added].Select(KeyOf), KeyOf), RuleTriggerKind.TagRemoved));
    }

    private static IEnumerable<NotedHappening> OfTags(IEnumerable<TaskTag> tags, RuleTriggerKind kind) =>
        tags.Select(tag => new NotedHappening(() => tag.TaskId, new TaskHappening(kind) { TagId = tag.TagId }));

    private static IEnumerable<NotedHappening> OfForms(ChangeTracker tracker) => tracker.TrackedEntries<TaskActivity>()
        .Where(entry => entry is { State: EntityState.Added, Entity.Kind: ActivityKind.CreatedThroughForm or ActivityKind.FormFilledIn })
        .Select(entry => new NotedHappening(() => entry.Entity.TaskId, new TaskHappening(RuleTriggerKind.FormFilledIn) { FormId = entry.Entity.TargetId }));

    private static (long TaskId, long TagId) KeyOf(TaskTag tag) => (tag.TaskId, tag.TagId);

    /// <summary>What happened to a value that was <paramref name="before" /> and is <paramref name="now" />, either null for none; null when it stayed.</summary>
    private static RuleTriggerChoice? ChangeOf<T>(T? before, T? now) where T : struct => (before, now) switch
    {
        (null, null) => null,
        (null, _) => RuleTriggerChoice.Set,
        (_, null) => RuleTriggerChoice.Cleared,
        _ => before.Equals(now) ? null : RuleTriggerChoice.Changed,
    };
}
