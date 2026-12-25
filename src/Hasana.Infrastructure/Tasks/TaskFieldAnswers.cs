using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskFieldAnswers(HasanaDbContext db, IActivityLog activity) : ITaskFieldAnswers
{
    public async Task SetAsync(TaskItem task, IReadOnlyDictionary<CustomField, FieldAnswer> answers, CancellationToken cancellationToken)
    {
        long[] fieldIds = answers.Keys.Select(field => field.Id).ToArray();
        Dictionary<long, TaskFieldValue> standing = await db.TaskFieldValues.Where(value => value.TaskId == task.Id && fieldIds.Contains(value.CustomFieldId))
            .ToDictionaryAsync(value => value.CustomFieldId, cancellationToken);
        foreach ((CustomField field, FieldAnswer answer) in answers.OrderBy(given => given.Key.Position).ThenBy(given => given.Key.Id))
        {
            TaskFieldValue? before = standing.GetValueOrDefault(field.Id);
            if (before is not null)
                db.TaskFieldValues.Remove(before);

            if (!answer.IsEmpty)
            {
                TaskFieldValue given = TaskFieldValue.From(field.Id, answer);
                given.TaskId = task.Id;
                db.TaskFieldValues.Add(given);
            }

            if (ChangeOf(new FieldEdit(field, before, answer)) is { } change)
                activity.Record(task, change);
        }
    }

    /// <summary>The activity <paramref name="edit" /> makes, or null when the value reads the same after it.</summary>
    private static ActivityChange? ChangeOf(FieldEdit edit)
    {
        string? before = edit.Before?.ReadAs(edit.Field.Options, CultureInfo.InvariantCulture);
        string? after = edit.After.ReadAs(edit.Field.Options, CultureInfo.InvariantCulture);
        if (before == after)
            return null;

        return after is null
            ? new ActivityChange(ActivityKind.FieldCleared, From: edit.Field.Name, TargetId: edit.Field.Id)
            : new ActivityChange(ActivityKind.FieldSet, From: edit.Field.Name, To: after.CutTo(TaskActivity.MAX_VALUE_LENGTH), TargetId: edit.Field.Id) { Replaced = before?.CutTo(TaskActivity.MAX_VALUE_LENGTH) };
    }

    /// <summary>A change of a field's value on one task, from the value it had, if any, to the one it gets.</summary>
    private sealed record FieldEdit(CustomField Field, TaskFieldValue? Before, FieldAnswer After);
}
